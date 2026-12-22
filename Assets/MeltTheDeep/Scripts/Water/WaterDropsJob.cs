using MeltTheDeep.Ice;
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
        public float radius; // from the litres, see RadiusOf
        public bool pulled;  // the vacuum has it

        // The size comes from the litres, so the water fills what the ice left. share = part of those litres that is
        // drawn: round drops leave gaps between them, and the gaps count as water too
        public static float RadiusOf(float litres, float share) => math.pow(litres * 0.001f * share * 3f / (4f * math.PI), 1f / 3f);
    }

    // Where one IceVolume is in the world and where its densities start in the shared array
    public struct IceGrid
    {
        public float3 origin;
        public int3 points;
        public float voxel;
        public int start;
    }

    // What the vacuum asks for in one step. active = false: nobody is sucking
    public struct Suction
    {
        public bool active;
        public float3 nozzle, forward;
        public float range, cosHalfAngle, pullSpeed, steering, absorbDistance;
        public float room; // litres that still fit in the tank
    }

    // One physics step of all the drops: 1) neighbours push, pull and merge  2) the vacuum pulls  3) each drop moves and hits the ice.
    // Burst compiles it to fast native code. It can only use plain values and native arrays, never GameObjects.
    [BurstCompile]
    public struct WaterDropsJob : IJob
    {
        public NativeList<Drop> drops;
        public NativeParallelMultiHashMap<int3, int> cells; // cell of space -> drops inside it
        public NativeList<int2> pairs; // drops near each other in this step
        [ReadOnly] public NativeArray<IceGrid> grids;
        [ReadOnly] public NativeArray<float> density;
        public float3 boundsMin, boundsMax; // the pool: closed on the sides and below, open above

        public float dt, share, gravity, drag, contactDrag, separation, cohesion, viscosity, support, iceGap;
        public int passes;
        public int mergeFrom; // drops merge only while there are more than this

        public Suction suction;
        public NativeReference<float> absorbed; // out: litres that reached the nozzle in this step

        const float Reach = 1.5f; // how far a drop notices its neighbours, in times the touching distance
        const float KeptWhenReleased = 0.1f; // when the vacuum stops, the drops fall instead of flying on past the player
        const int Substeps = 2; // two small moves instead of a long one, or fast drops would cross thin ice

        float maxMerged; // litres of the biggest drop a fusion can make

        public void Execute()
        {
            absorbed.Value = 0f;
            Neighbours();
            for (int i = 0; i < drops.Length; i++)
            {
                Drop d = drops[i];
                for (int s = 0; s < Substeps && d.litres > 0f; s++) Move(ref d, dt / Substeps);
                drops[i] = d;
            }

            // Merged and absorbed drops have 0 litres: the last one takes their place
            for (int i = drops.Length - 1; i >= 0; i--)
                if (drops[i].litres <= 0f) drops.RemoveAtSwapBack(i);
        }

        void Neighbours()
        {
            FindPairs();

            // Fusion: only near the cap, to make room for new drops
            int alive = drops.Length;
            for (int p = 0; p < pairs.Length && alive > mergeFrom; p++)
            {
                Drop a = drops[pairs[p].x], b = drops[pairs[p].y];
                if (a.litres <= 0f || b.litres <= 0f || a.litres + b.litres > maxMerged) continue;
                if (math.distance(a.position, b.position) > a.radius + b.radius) continue;
                Merge(ref a, ref b);
                alive--;
                drops[pairs[p].x] = a; drops[pairs[p].y] = b;
            }

            // Every push moves a drop into the next one, so one pass is not enough to hold a tall pile:
            // the weight would squash it and the water would take less room than it should
            for (int k = 0; k < passes; k++)
                for (int p = 0; p < pairs.Length; p++)
                {
                    Drop a = drops[pairs[p].x], b = drops[pairs[p].y];
                    if (a.litres <= 0f || b.litres <= 0f) continue;
                    if (a.pulled || b.pulled) continue; // they would block each other at the nozzle and fly past it
                    Push(ref a, ref b, k == 0);
                    drops[pairs[p].x] = a; drops[pairs[p].y] = b;
                }
        }

        // Comparing every pair of 1000 drops is half a million tests. Space is split in cells instead,
        // and each drop only looks at its own cell and the 26 around it.
        void FindPairs()
        {
            float biggest = 0f, total = 0f;
            for (int i = 0; i < drops.Length; i++)
            {
                Drop d = drops[i];
                d.radius = Drop.RadiusOf(d.litres, share);
                drops[i] = d;
                biggest = math.max(biggest, d.radius);
                total += d.litres;
            }
            // Without this limit the first drops of the list would swallow all the water
            maxMerged = 3f * total / math.max(1, drops.Length);

            float size = biggest * 2f * Reach; // the cells must be as big as the reach of the biggest drop
            cells.Clear();
            pairs.Clear();
            for (int i = 0; i < drops.Length; i++)
            {
                Drop a = drops[i];
                int3 cell = CellOf(a.position, size);
                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                {
                    if (!cells.TryGetFirstValue(cell + new int3(x, y, z), out int j, out var next)) continue;
                    do
                    {
                        float reach = (a.radius + drops[j].radius) * Reach;
                        if (math.distancesq(a.position, drops[j].position) < reach * reach) pairs.Add(new int2(i, j));
                    }
                    while (cells.TryGetNextValue(out j, ref next));
                }
                cells.Add(cell, i); // after looking: each pair is found only once
            }
        }

        // 'a' keeps all the water of both, at their average speed and place by weight
        void Merge(ref Drop a, ref Drop b)
        {
            float part = b.litres / (a.litres + b.litres);
            a.position = math.lerp(a.position, b.position, part);
            a.velocity = math.lerp(a.velocity, b.velocity, part);
            a.litres += b.litres;
            a.radius = Drop.RadiusOf(a.litres, share);
            b.litres = 0f;
        }

        // firstPass: the pull and the viscosity act once per step, the separation in every pass
        void Push(ref Drop a, ref Drop b, bool firstPass)
        {
            float touch = a.radius + b.radius;  // closer than this they overlap
            float reach = touch * Reach;        // further than this they ignore each other
            float distance = math.distance(a.position, b.position);
            if (distance >= reach || (!firstPass && distance >= touch)) return;

            float3 direction = distance > 1e-5f ? (b.position - a.position) / distance : new float3(0f, 1f, 0f);
            float3 relative = b.velocity - a.velocity;
            if (distance < touch)
            {
                // Overlap: move apart, and stop getting closer. In height the one on top moves more, because the one below
                // has the pile, and in the end the ice, under it. Sideways both move the same: that is what levels the water
                float up = 0.5f + 0.5f * support * math.sign(direction.y);
                float3 moveB = new float3(0.5f, up, 0.5f);
                float3 push = direction * ((touch - distance) * separation);
                a.position -= push * (1f - moveB); b.position += push * moveB;
                float3 closing = direction * math.min(0f, math.dot(relative, direction));
                a.velocity += closing * (1f - moveB); b.velocity -= closing * moveB;
            }
            else
            {
                // Near: pull a little, so puddles hold together
                float3 pull = direction * (cohesion * dt * (1f - (distance - touch) / (reach - touch)));
                a.velocity += pull; b.velocity -= pull;
            }
            if (!firstPass) return;
            // Viscosity: neighbours end up moving alike
            float3 shared = relative * math.min(0.25f, viscosity * dt * (1f - distance / reach));
            a.velocity += shared; b.velocity -= shared;
        }

        // Steers the drop towards the nozzle and takes its water when it arrives. True while it is being pulled
        bool Suck(ref Drop d, float step)
        {
            if (!suction.active) return false;
            float3 toNozzle = suction.nozzle - d.position;
            float distance = math.length(toNozzle);

            // Before the cone: a drop that comes from below leaves the cone just before arriving
            if (distance < suction.absorbDistance)
            {
                float taken = math.min(d.litres, suction.room - absorbed.Value); // what does not fit stays in the drop
                d.litres -= taken;
                absorbed.Value += taken;
                return d.litres <= 0f; // the tank is full: let go of what is left
            }
            // Dot product = cosine of the angle: inside the cone when it is bigger than the one of the half angle
            bool inCone = math.dot(suction.forward, -toNozzle / distance) >= suction.cosHalfAngle;
            // The cone only chooses new drops. One already caught follows the nozzle until it goes in, even if the player turns
            if (distance > suction.range || (!inCone && !d.pulled)) return false;

            // Correct the velocity instead of adding a force: a plain pull would throw the drops past the nozzle
            float3 wanted = toNozzle / distance * suction.pullSpeed * math.lerp(1f, 0.5f, distance / suction.range);
            d.velocity += (wanted - d.velocity) * math.min(1f, suction.steering * step);
            return true;
        }

        void Move(ref Drop d, float step)
        {
            d.velocity.y += gravity * step;
            bool wasPulled = d.pulled;
            d.pulled = Suck(ref d, step);
            if (wasPulled && !d.pulled) d.velocity *= KeptWhenReleased;
            if (d.litres <= 0f) return;
            d.velocity /= 1f + drag * step;
            float maxSpeed = 0.11f / step; // less than half a voxel per move
            float speed = math.length(d.velocity);
            if (speed > maxSpeed) d.velocity *= maxSpeed / speed;

            float3 before = d.position;
            d.position += d.velocity * step;

            float radius = math.min(d.radius, iceGap); // big drops press against the ice: rigid, they would plug every narrow hole
            float solid = Sample(d.position, radius, out float3 gradient);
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
                    if (d.pulled)
                    {
                        // Ice between the drop and the nozzle: climb along the surface instead of pushing against it
                        float3 way = math.normalizesafe(suction.nozzle - d.position);
                        if (into.y < 0f) way.y += 1f; // out of a hole is up, but under a roof up is a dead end
                        way -= into * math.dot(way, into);
                        d.velocity = math.normalizesafe(way) * (suction.pullSpeed * 0.5f);
                    }
                }
                else
                {
                    // Deep in the ice there is no slope to follow: go back and climb
                    d.position = before + new float3(0f, radius, 0f);
                    d.velocity = 0f;
                }
            }
            StayInPool(ref d, radius);
        }

        void StayInPool(ref Drop d, float radius)
        {
            float3 min = boundsMin + radius, max = boundsMax - radius;
            max.y = float.MaxValue;
            float3 inside = math.clamp(d.position, min, max);
            d.velocity = math.select(d.velocity, 0f, inside != d.position); // stop only on the side it hit
            d.position = inside;
        }

        // How solid a point is (0 air, 1 solid): the highest of all the volumes, ice or rock
        float Sample(float3 point, float radius, out float3 gradient)
        {
            float best = 0f;
            gradient = 0f;
            for (int i = 0; i < grids.Length; i++)
            {
                float value = SampleGrid(grids[i], point, radius, out float3 g);
                if (value > best) { best = value; gradient = g; }
            }
            return best;
        }

        // Blends the 8 densities around the point (trilinear). The gradient comes from the same 8 values
        float SampleGrid(in IceGrid grid, float3 point, float radius, out float3 gradient)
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
        public float stretchPerSpeed, maxStretch, ahead;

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
                matrices[i] = float4x4.TRS(d.position + d.velocity * ahead, rotation, new float3(side, stretch, side) * d.radius);
            }
        }
    }
}
