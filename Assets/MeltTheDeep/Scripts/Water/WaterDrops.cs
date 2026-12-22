using MeltTheDeep.Ice;
using MeltTheDeep.Tools;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace MeltTheDeep.Water
{
    // The loose water: up to 1000 drops that are not GameObjects. It creates them from the melted litres
    // and moves them with WaterDropsJob. WaterDropsRenderer draws them.
    public class WaterDrops : MonoBehaviour
    {
        [SerializeField] JetTool jetTool;
        [Tooltip("Ice and rock the drops collide with")]
        [SerializeField] IceVolume[] volumes;

        [Header("Drops")]
        [SerializeField, Range(16, 1000)] int maxDrops = 1000;
        [Tooltip("Part of the litres of a drop that is drawn as a ball. Water takes 92% of the room of its ice, and stacked balls leave more than a third of air (0.92 x 0.59). Lower = the hole looks less full")]
        [SerializeField, Range(0.2f, 1f)] float drawnShare = 0.54f;
        [Tooltip("With a strong jet the drops carry more litres, there are not more of them")]
        [SerializeField, Min(1)] int maxDropsPerStep = 3;
        [SerializeField, Min(0.01f)] float minLitresPerDrop = 0.25f;
        [Tooltip("From this share of the maximum, drops that touch merge to make room")]
        [SerializeField, Range(0.1f, 1f)] float mergeAtFill = 0.85f;
        [SerializeField, Min(0f)] float spawnSpeed = 0.6f;

        [Header("Motion")]
        [SerializeField] float gravity = -9.81f;
        [SerializeField, Min(0f)] float drag = 0.4f;
        [SerializeField, Min(0f)] float contactDrag = 1.5f;
        [SerializeField, Range(0f, 1f)] float separation = 0.8f;
        [Tooltip("Times the drops are pushed apart in one step. More = tall piles are squashed less, but slower")]
        [SerializeField, Range(1, 12)] int passes = 4;
        [Tooltip("How much the drop below holds the one on top. 0 = both move the same")]
        [SerializeField, Range(0f, 1f)] float support = 0.8f;
        [Tooltip("The centre of a drop never gets closer than this to the ice (m). Smaller = big drops fit through narrower holes")]
        [SerializeField, Range(0.01f, 0.06f)] float iceGap = 0.04f;
        [SerializeField, Min(0f)] float cohesion = 1.5f;
        [SerializeField, Min(0f)] float viscosity = 2f;

        NativeList<Drop> drops;
        NativeParallelMultiHashMap<int3, int> cells;
        NativeList<int2> pairs;
        NativeArray<IceGrid> grids;
        NativeArray<float> density; // copy of the densities of all the volumes, one after another
        int[] copiedVersion;
        Bounds pool;

        NativeReference<float> absorbed; // the job writes here the litres the vacuum took
        Suction suction;                 // asked by the vacuum for the next step only
        WaterTank suctionTank;

        const float SpawnGap = 0.16f, SpawnJitter = 0.06f; // metres: out of the ice, and not all in the same point
        float pendingLitres; // melted water that is not a drop yet
        Vector3 spawnPoint, spawnDirection;

        public NativeList<Drop> Drops => drops;
        public int MaxDrops => maxDrops;
        public float TakenLitres { get; private set; } // everything the vacuum ever took
        public Bounds Pool => pool;

        // Loose litres. Melted = loose + what went into the tank: water is never lost
        public float TotalLitres
        {
            get
            {
                float sum = pendingLitres;
                for (int i = 0; i < drops.Length; i++) sum += drops[i].litres;
                return sum;
            }
        }

        void Awake()
        {
            // Native memory is not cleaned by the garbage collector: OnDestroy has to free it
            drops = new NativeList<Drop>(maxDrops, Allocator.Persistent);
            cells = new NativeParallelMultiHashMap<int3, int>(maxDrops, Allocator.Persistent);
            pairs = new NativeList<int2>(maxDrops * 16, Allocator.Persistent);
            absorbed = new NativeReference<float>(Allocator.Persistent);
        }

        // Start and not Awake: the volumes create their densities in their own Awake
        void Start()
        {
            grids = new NativeArray<IceGrid>(volumes.Length, Allocator.Persistent);
            copiedVersion = new int[volumes.Length];
            int total = 0;
            for (int i = 0; i < volumes.Length; i++)
            {
                IceVolume v = volumes[i];
                if (v == null || !v.HasData)
                {
                    Debug.LogError("WaterDrops: every volume must be assigned and active.", this);
                    enabled = false;
                    return;
                }
                Vector3Int p = v.PointCount;
                grids[i] = new IceGrid { origin = v.transform.position, points = new int3(p.x, p.y, p.z), voxel = v.VoxelSize, start = total };
                total += p.x * p.y * p.z;

                var box = new Bounds();
                box.SetMinMax(v.transform.position, v.transform.position + (Vector3)v.CellCount * v.VoxelSize);
                if (i == 0) pool = box; else pool.Encapsulate(box);
            }
            density = new NativeArray<float>(total, Allocator.Persistent);
        }

        void OnDestroy()
        {
            if (drops.IsCreated) drops.Dispose();
            if (cells.IsCreated) cells.Dispose();
            if (pairs.IsCreated) pairs.Dispose();
            if (absorbed.IsCreated) absorbed.Dispose();
            if (grids.IsCreated) grids.Dispose();
            if (density.IsCreated) density.Dispose();
        }

        void OnEnable()  { if (jetTool) jetTool.Melted += AddLitres; }
        void OnDisable() { if (jetTool) jetTool.Melted -= AddLitres; }

        void AddLitres(Vector3 point, Vector3 normal, float litres)
        {
            pendingLitres += litres;
            // Back along the jet, not along the normal: the ray came through there, so it is free.
            // In a narrow hole the normal points at the opposite wall
            spawnDirection = (jetTool.PlayerCamera.transform.position - point).normalized;
            spawnPoint = point + spawnDirection * SpawnGap;
        }

        // The vacuum calls this every FixedUpdate while it sucks. It lasts one step: if it stops asking, the drops fall
        public void Suck(Suction request, WaterTank tank)
        {
            suction = request;
            suction.active = true;
            suctionTank = tank;
        }

        void FixedUpdate()
        {
            Spawn();
            if (drops.Length > 0) Step();
            suction.active = false;
        }

        void Step()
        {
            CopyChangedDensity();
            if (suction.active) suction.room = suctionTank.Room;

            new WaterDropsJob
            {
                drops = drops, cells = cells, pairs = pairs, grids = grids, density = density,
                boundsMin = pool.min, boundsMax = pool.max,
                dt = Time.fixedDeltaTime, share = drawnShare, gravity = gravity, drag = drag, contactDrag = contactDrag,
                separation = separation, cohesion = cohesion, viscosity = viscosity, passes = passes, support = support, iceGap = iceGap,
                mergeFrom = Mathf.RoundToInt(maxDrops * mergeAtFill),
                suction = suction, absorbed = absorbed
            }.Schedule().Complete(); // wait here: nothing else touches the drops meanwhile

            if (absorbed.Value > 0f) TakenLitres += suctionTank.Add(absorbed.Value);
        }

        void Spawn()
        {
            int count = Mathf.Min(maxDropsPerStep, Mathf.FloorToInt(pendingLitres / minLitresPerDrop));
            count = Mathf.Min(count, maxDrops - drops.Length); // no room: the water waits
            if (count <= 0) return;

            float litres = pendingLitres / count;
            for (int i = 0; i < count; i++)
                drops.Add(new Drop
                {
                    position = spawnPoint + UnityEngine.Random.insideUnitSphere * SpawnJitter,
                    velocity = (spawnDirection + UnityEngine.Random.insideUnitSphere * 0.5f) * spawnSpeed,
                    litres = litres,
                    radius = Drop.RadiusOf(litres, drawnShare)
                });
            pendingLitres = 0f;
        }

        void CopyChangedDensity()
        {
            for (int i = 0; i < volumes.Length; i++)
            {
                if (volumes[i].Version == copiedVersion[i]) continue;
                volumes[i].CopyDensityTo(density, grids[i].start);
                copiedVersion[i] = volumes[i].Version;
            }
        }
    }
}
