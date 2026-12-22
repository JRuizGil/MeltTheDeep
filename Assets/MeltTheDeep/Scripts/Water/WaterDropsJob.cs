using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace MeltTheDeep.Water
{
    public struct Drop
    {
        public float3 position, velocity;
        public float litres;
    }

    // Where one IceVolume is in the world and where its densities start in the shared array
    public struct IceGrid
    {
        public float3 origin;
        public int3 points;
        public float voxel;
        public int start;
    }

    // One physics step of all the drops: 1) neighbours push, pull and merge  2) each drop moves and hits the ice.
    // Burst compiles it to fast native code. It can only use plain values and native arrays, never GameObjects.
    [BurstCompile]
    public struct WaterDropsJob : IJob
    {
        public NativeList<Drop> drops;
        public NativeParallelMultiHashMap<int3, int> cells; // cell of space -> drops inside it
        [ReadOnly] public NativeArray<IceGrid> grids;
        [ReadOnly] public NativeArray<float> density;
        public float3 boundsMin, boundsMax; // the pool: closed on the sides and below, open above

        public float dt, radius, gravity, drag, contactDrag, separation, cohesion, viscosity;
        public int mergeFrom; // drops merge only while there are more than this

        const int Substeps = 2; // two small moves instead of a long one, or fast drops would cross thin ice

        public void Execute()
        {
            Neighbours();
            for (int i = 0; i < drops.Length; i++)
            {
                Drop d = drops[i];
                for (int s = 0; s < Substeps; s++) Move(ref d, dt / Substeps);
                drops[i] = d;
            }
        }

        // Comparing every pair of 1000 drops is half a million tests. Space is split in cells instead,
        // and each drop only looks at its own cell and the 26 around it.
        void Neighbours()
        {
            float touch = radius * 2f;     // closer than this they overlap
            float reach = touch * 1.5f;    // further than this they ignore each other
            cells.Clear();
            float total = 0f;
            for (int i = 0; i < drops.Length; i++)
            {
                cells.Add(CellOf(drops[i].position, reach), i);
                total += drops[i].litres;
            }
            // Without this limit the first drops of the list would swallow all the water
            float maxMerged = drops.Length > 0 ? 3f * total / drops.Length : 0f;

            int alive = drops.Length;
            for (int i = 0; i < drops.Length; i++)
            {
                Drop a = drops[i];
                int3 cell = CellOf(a.position, reach);
                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                {
                    if (!cells.TryGetFirstValue(cell + new int3(x, y, z), out int j, out var next)) continue;
                    do
                    {
                        if (j <= i || a.litres <= 0f) continue; // each pair only once
                        Drop b = drops[j];
                        float distance = math.distance(a.position, b.position);
                        if (b.litres <= 0f || distance >= reach) continue;

                        if (alive > mergeFrom && distance < touch && a.litres + b.litres < maxMerged) { Merge(ref a, ref b); alive--; }
                        else Push(ref a, ref b, distance, touch, reach);
                        drops[j] = b;
                    }
                    while (cells.TryGetNextValue(out j, ref next));
                }
                drops[i] = a;
            }

            // A merged drop is left with 0 litres: the last one takes its place
            for (int i = drops.Length - 1; i >= 0; i--)
                if (drops[i].litres <= 0f) drops.RemoveAtSwapBack(i);
        }

        // Fusion: 'a' keeps all the water of both, at their average speed and place by weight
        static void Merge(ref Drop a, ref Drop b)
        {
            float share = b.litres / (a.litres + b.litres);
            a.position = math.lerp(a.position, b.position, share);
            a.velocity = math.lerp(a.velocity, b.velocity, share);
            a.litres += b.litres;
            b.litres = 0f;
        }

        void Push(ref Drop a, ref Drop b, float distance, float touch, float reach)
        {
            float3 direction = distance > 1e-5f ? (b.position - a.position) / distance : new float3(0f, 1f, 0f);
            float3 relative = b.velocity - a.velocity;
            if (distance < touch)
            {
                // Overlap: move apart, and stop getting closer
                float3 push = direction * ((touch - distance) * 0.5f * separation);
                a.position -= push; b.position += push;
                float closing = math.min(0f, math.dot(relative, direction));
                a.velocity += direction * (closing * 0.5f); b.velocity -= direction * (closing * 0.5f);
            }
            else
            {
                // Near: pull a little, so puddles hold together
                float3 pull = direction * (cohesion * dt * (1f - (distance - touch) / (reach - touch)));
                a.velocity += pull; b.velocity -= pull;
            }
            // Viscosity: neighbours end up moving alike
            float3 shared = relative * math.min(0.25f, viscosity * dt * (1f - distance / reach));
            a.velocity += shared; b.velocity -= shared;
        }

        void Move(ref Drop d, float step)
        {
            d.velocity.y += gravity * step;
            d.velocity /= 1f + drag * step;
            float maxSpeed = 0.11f / step; // less than half a voxel per move
            float speed = math.length(d.velocity);
            if (speed > maxSpeed) d.velocity *= maxSpeed / speed;

            float3 before = d.position;
            d.position += d.velocity * step;

            float solid = Sample(d.position, out float3 gradient);
            if (solid > IceVolume.IsoLevel)
            {
                float slope = math.length(gradient);
                if (slope > 1e-4f)
                {
                    // The gradient points to where the ice is denser, so the way out is the opposite
                    float3 into = gradient / slope;
                    d.position -= into * math.min((solid - IceVolume.IsoLevel) / slope, radius * 2f);
                    d.velocity -= into * math.max(0f, math.dot(d.velocity, into)); // no bounce: only slides
                    d.velocity /= 1f + contactDrag * step;
                }
                else
                {
                    // Deep in the ice there is no slope to follow: go back and climb
                    d.position = before + new float3(0f, radius, 0f);
                    d.velocity = 0f;
                }
            }
            StayInPool(ref d);
        }

        void StayInPool(ref Drop d)
        {
            float3 min = boundsMin + radius, max = boundsMax - radius;
            max.y = float.MaxValue;
            float3 inside = math.clamp(d.position, min, max);
            d.velocity = math.select(d.velocity, 0f, inside != d.position); // stop only on the side it hit
            d.position = inside;
        }

        // How solid a point is (0 air, 1 solid): the highest of all the volumes, ice or rock
        float Sample(float3 point, out float3 gradient)
        {
            float best = 0f;
            gradient = 0f;
            for (int i = 0; i < grids.Length; i++)
            {
                float value = SampleGrid(grids[i], point, out float3 g);
                if (value > best) { best = value; gradient = g; }
            }
            return best;
        }

        // Blends the 8 densities around the point (trilinear). The gradient comes from the same 8 values
        float SampleGrid(in IceGrid grid, float3 point, out float3 gradient)
        {
            gradient = 0f;
            float3 local = (point - grid.origin) / grid.voxel;
            if (math.any(local < 0f) || math.any(local >= grid.points - 1)) return 0f;

            int3 c = (int3)math.floor(local);
            float3 t = local - c;
            int sy = grid.points.x, sz = grid.points.x * grid.points.y; // same order as IceVolume.Index
            int k = grid.start + c.x + sy * c.y + sz * c.z;
            // Four edges along z, packed: (x0y0, x1y0, x0y1, x1y1) at z0 and z1
            float4 z0 = new float4(density[k], density[k + 1], density[k + sy], density[k + sy + 1]);
            float4 z1 = new float4(density[k + sz], density[k + sz + 1], density[k + sz + sy], density[k + sz + sy + 1]);
            float4 e = math.lerp(z0, z1, t.z);
            float4 dz = z1 - z0;

            gradient = new float3(
                math.lerp(e.y - e.x, e.w - e.z, t.y),
                math.lerp(e.z - e.x, e.w - e.y, t.x),
                math.lerp(math.lerp(dz.x, dz.y, t.x), math.lerp(dz.z, dz.w, t.x), t.y)) / grid.voxel;
            float value = math.lerp(math.lerp(e.x, e.y, t.x), math.lerp(e.z, e.w, t.x), t.y);
            // The density grows 1 per voxel at the surface: this keeps the centre one radius away from it
            return value + math.min(0.3f, radius / grid.voxel);
        }

        static int3 CellOf(float3 position, float size) => (int3)math.floor(position / size);
    }

    // Turns each drop into the matrix that draws it, stretched along its velocity
    [BurstCompile]
    public struct DropMatricesJob : IJob
    {
        [ReadOnly] public NativeList<Drop> drops;
        [WriteOnly] public NativeArray<Matrix4x4> matrices;
        public float radius, stretchPerSpeed, maxStretch, ahead;

        public void Execute()
        {
            for (int i = 0; i < drops.Length; i++)
            {
                Drop d = drops[i];
                float speed = math.length(d.velocity);
                float stretch = math.min(1f + speed * stretchPerSpeed, maxStretch);
                float side = 1f / math.sqrt(stretch); // longer but thinner: same volume
                quaternion rotation = speed > 0.01f ? Quaternion.FromToRotation(Vector3.up, d.velocity) : quaternion.identity;
                // Drops move 50 times per second; drawing them a bit ahead hides the steps at higher frame rates
                matrices[i] = float4x4.TRS(d.position + d.velocity * ahead, rotation, new float3(side, stretch, side) * radius);
            }
        }
    }
}
