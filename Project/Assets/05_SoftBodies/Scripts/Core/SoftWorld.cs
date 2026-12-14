// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace PhysicsSim.SoftBodies
{
    /// <summary> A closed ring of particles, counter-clockwise, held together by constraints </summary>
    public sealed class SoftBody
    {
        public int First, Count;
        /// <summary> Edge compliance (m/N); 0 keeps the perimeter rigid </summary>
        public float EdgeCompliance;
        public bool UseArea;
        /// <summary> Area compliance; with <see cref="Pressure"/> it makes a balloon </summary>
        public float AreaCompliance;
        /// <summary> Target area as a multiple of the rest area: above 1 inflates, below 1 deflates </summary>
        public float Pressure = 1f;
        public bool UseShapeMatching;
        /// <summary> Fraction of the way to the best-fit rigid shape moved per substep (Müller 2005) </summary>
        public float ShapeStiffness = 0.5f;
        public int Tag;

        internal float[] restLength;
        internal float restArea;
        /// <summary> Rest positions relative to the rest centre of mass </summary>
        internal float[] qx, qy;
        internal float areaLambda;
        internal float[] edgeLambda;

        // Bounding box, refreshed every substep
        internal float minX, minY, maxX, maxY;

        public float RestArea => restArea;
    }

    /// <summary> Static convex polygon (counter-clockwise) the soft bodies land on </summary>
    public sealed class StaticPolygon
    {
        public readonly float[] X, Y;

        public StaticPolygon(float[] x, float[] y) { X = x; Y = y; }

        public static StaticPolygon Box(float cx, float cy, float halfWidth, float halfHeight, float angle = 0)
        {
            float c = MathF.Cos(angle), s = MathF.Sin(angle);
            var x = new float[4];
            var y = new float[4];
            float[] lx = { -halfWidth, halfWidth, halfWidth, -halfWidth };
            float[] ly = { -halfHeight, -halfHeight, halfHeight, halfHeight };
            for (int i = 0; i < 4; i++)
            {
                x[i] = cx + c * lx[i] - s * ly[i];
                y[i] = cy + s * lx[i] + c * ly[i];
            }
            return new StaticPolygon(x, y);
        }
    }

    /// <summary>
    ///     2D soft bodies as rings of particles, solved with XPBD in small substeps (one iteration each):
    ///     edge lengths, enclosed area (pressure) and shape matching, plus collisions with static polygons and between
    ///     bodies (a particle inside another ring is pushed out through the nearest edge).
    /// </summary>
    public sealed class SoftWorld
    {
        public float GravityY = -9.81f;
        public int Substeps = 12;
        public float Friction = 0.4f;
        /// <summary> Fraction of velocity lost per second </summary>
        public float Damping = 0.05f;

        public readonly List<SoftBody> Bodies = new List<SoftBody>();
        public readonly List<StaticPolygon> Statics = new List<StaticPolygon>();
        public int Count { get; private set; }
        public float Time { get; private set; }
        public int LastCollisionCount { get; private set; }

        float[] x = new float[256], y = new float[256], px = new float[256], py = new float[256];
        float[] vx = new float[256], vy = new float[256], w = new float[256];

        public int Grabbed = -1;
        public float GrabX, GrabY;

        public float X(int i) => x[i];
        public float Y(int i) => y[i];
        public float VelocityX(int i) => vx[i];
        public float VelocityY(int i) => vy[i];
        public float InvMass(int i) => w[i];

        public void Clear()
        {
            Bodies.Clear();
            Statics.Clear();
            Count = 0;
            Time = 0;
            Grabbed = -1;
        }

        int AddParticle(float px0, float py0, float invMass)
        {
            if (Count == x.Length)
            {
                int n = Count * 2;
                Array.Resize(ref x, n); Array.Resize(ref y, n); Array.Resize(ref px, n); Array.Resize(ref py, n);
                Array.Resize(ref vx, n); Array.Resize(ref vy, n); Array.Resize(ref w, n);
            }
            int i = Count++;
            x[i] = px[i] = px0;
            y[i] = py[i] = py0;
            vx[i] = vy[i] = 0;
            w[i] = invMass;
            return i;
        }

        /// <summary> Adds a ring body; the points must go counter-clockwise. Total mass is spread over the particles </summary>
        public SoftBody AddBody(IReadOnlyList<(float x, float y)> ring, float mass)
        {
            var body = new SoftBody { First = Count, Count = ring.Count };
            float invMass = ring.Count / mass;
            foreach (var (rx, ry) in ring) AddParticle(rx, ry, invMass);

            body.restLength = new float[body.Count];
            body.edgeLambda = new float[body.Count];
            for (int k = 0; k < body.Count; k++)
            {
                int a = body.First + k, b = body.First + (k + 1) % body.Count;
                body.restLength[k] = MathF.Sqrt((x[b] - x[a]) * (x[b] - x[a]) + (y[b] - y[a]) * (y[b] - y[a]));
            }
            body.restArea = Area(body);
            var (cx, cy) = Center(body);
            body.qx = new float[body.Count];
            body.qy = new float[body.Count];
            for (int k = 0; k < body.Count; k++)
            {
                body.qx[k] = x[body.First + k] - cx;
                body.qy[k] = y[body.First + k] - cy;
            }
            Bodies.Add(body);
            return body;
        }

        public void SetVelocity(SoftBody body, float velocityX, float velocityY)
        {
            for (int k = 0; k < body.Count; k++)
            {
                int i = body.First + k;
                vx[i] = velocityX;
                vy[i] = velocityY;
            }
        }

        // ------------------------------------------------------------------ geometry

        /// <summary> Signed area (shoelace formula): positive for a counter-clockwise ring </summary>
        public float Area(SoftBody b)
        {
            float a = 0;
            for (int k = 0; k < b.Count; k++)
            {
                int i = b.First + k, j = b.First + (k + 1) % b.Count;
                a += x[i] * y[j] - x[j] * y[i];
            }
            return 0.5f * a;
        }

        /// <summary> Centre of mass of the particles (all particles of a body weigh the same) </summary>
        public (float x, float y) Center(SoftBody b)
        {
            float cx = 0, cy = 0;
            for (int k = 0; k < b.Count; k++)
            {
                cx += x[b.First + k];
                cy += y[b.First + k];
            }
            return (cx / b.Count, cy / b.Count);
        }

        public bool Contains(SoftBody b, float qx, float qy)
        {
            // Crossing number: odd crossings of a ray to the right means inside
            bool inside = false;
            for (int k = 0, j = b.Count - 1; k < b.Count; j = k++)
            {
                float xi = x[b.First + k], yi = y[b.First + k], xj = x[b.First + j], yj = y[b.First + j];
                if ((yi > qy) != (yj > qy) && qx < (xj - xi) * (qy - yi) / (yj - yi) + xi) inside = !inside;
            }
            return inside;
        }

        // ------------------------------------------------------------------ stepping

        public void Step(float dt)
        {
            int substeps = Math.Max(1, Substeps);
            float h = dt / substeps;
            int collisions = 0;
            for (int s = 0; s < substeps; s++) collisions += Substep(h);
            LastCollisionCount = collisions / substeps;
            Time += dt;
        }

        int Substep(float h)
        {
            float keep = MathF.Max(0f, 1f - Damping * h);
            for (int i = 0; i < Count; i++)
            {
                px[i] = x[i];
                py[i] = y[i];
                if (w[i] == 0 || i == Grabbed) continue;
                vx[i] *= keep;
                vy[i] = vy[i] * keep + GravityY * h;
                x[i] += vx[i] * h;
                y[i] += vy[i] * h;
            }
            if (Grabbed >= 0)
            {
                x[Grabbed] = GrabX;
                y[Grabbed] = GrabY;
            }

            float invH2 = 1f / (h * h);
            foreach (var b in Bodies)
            {
                SolveEdges(b, b.EdgeCompliance * invH2);
                if (b.UseArea) SolveArea(b, b.AreaCompliance * invH2);
                if (b.UseShapeMatching) SolveShapeMatching(b);
            }
            int collisions = SolveBodyCollisions();
            collisions += SolveStatics();

            float inv = 1f / h;
            for (int i = 0; i < Count; i++)
            {
                vx[i] = (x[i] - px[i]) * inv;
                vy[i] = (y[i] - py[i]) * inv;
            }
            return collisions;
        }

        float Weight(int i) => i == Grabbed ? 0f : w[i];

        bool reverse;

        void SolveEdges(SoftBody b, float alphaTilde)
        {
            // Gauss-Seidel in one fixed order pushes errors around the ring one way: a balloon at rest starts to
            // roll. Alternating the direction every substep cancels that bias
            reverse = !reverse;
            for (int step = 0; step < b.Count; step++)
            {
                int k = reverse ? b.Count - 1 - step : step;
                int i = b.First + k, j = b.First + (k + 1) % b.Count;
                float wi = Weight(i), wj = Weight(j);
                float dx = x[j] - x[i], dy = y[j] - y[i];
                float length = MathF.Sqrt(dx * dx + dy * dy);
                if (length < 1e-9f || wi + wj == 0) continue;
                float c = length - b.restLength[k];
                // One iteration per substep, so the multiplier starts at zero each time
                float dl = -c / (wi + wj + alphaTilde);
                float nx = dx / length, ny = dy / length;
                x[i] -= wi * dl * nx; y[i] -= wi * dl * ny;
                x[j] += wj * dl * nx; y[j] += wj * dl * ny;
            }
        }

        /// <summary>
        ///     Area constraint C = A − p·A₀. Its gradient at a particle is half the perpendicular of the chord between
        ///     its two neighbours: area grows fastest by pushing each particle straight out
        /// </summary>
        void SolveArea(SoftBody b, float alphaTilde)
        {
            float c = Area(b) - b.Pressure * b.restArea;
            float denominator = alphaTilde;
            int n = b.Count;
            for (int k = 0; k < n; k++)
            {
                int prev = b.First + (k + n - 1) % n, next = b.First + (k + 1) % n;
                float gx = 0.5f * (y[next] - y[prev]), gy = 0.5f * (x[prev] - x[next]);
                denominator += Weight(b.First + k) * (gx * gx + gy * gy);
            }
            if (denominator < 1e-12f) return;
            float dl = -c / denominator;

            // Gradients come from the positions before this update, so compute them all first
            Span<float> gxs = n <= 256 ? stackalloc float[n] : new float[n];
            Span<float> gys = n <= 256 ? stackalloc float[n] : new float[n];
            for (int k = 0; k < n; k++)
            {
                int prev = b.First + (k + n - 1) % n, next = b.First + (k + 1) % n;
                gxs[k] = 0.5f * (y[next] - y[prev]);
                gys[k] = 0.5f * (x[prev] - x[next]);
            }
            for (int k = 0; k < n; k++)
            {
                int i = b.First + k;
                float wi = Weight(i);
                x[i] += wi * dl * gxs[k];
                y[i] += wi * dl * gys[k];
            }
        }

        /// <summary>
        ///     Shape matching: find the rotation R that best maps the rest shape onto the current particles (in 2D the
        ///     polar decomposition has a closed form, an angle), then pull each particle toward R·q + c
        /// </summary>
        void SolveShapeMatching(SoftBody b)
        {
            var (cx, cy) = Center(b);
            float angle = BestRotation(b, cx, cy);
            float co = MathF.Cos(angle), si = MathF.Sin(angle);
            float s = Math.Clamp(b.ShapeStiffness, 0f, 1f);
            for (int k = 0; k < b.Count; k++)
            {
                int i = b.First + k;
                if (Weight(i) == 0) continue;
                float gx = cx + co * b.qx[k] - si * b.qy[k];
                float gy = cy + si * b.qx[k] + co * b.qy[k];
                x[i] += (gx - x[i]) * s;
                y[i] += (gy - y[i]) * s;
            }
        }

        /// <summary> Where shape matching pulls particle k: the rest shape, rotated by θ and moved to (cx, cy) </summary>
        public (float x, float y) Goal(SoftBody b, int k, float cx, float cy, float angle)
        {
            float co = MathF.Cos(angle), si = MathF.Sin(angle);
            return (cx + co * b.qx[k] - si * b.qy[k], cy + si * b.qx[k] + co * b.qy[k]);
        }

        /// <summary> Angle θ minimising Σ |R(θ)·q − p|²: tan θ = Σ (q × p) / Σ (q · p) </summary>
        public float BestRotation(SoftBody b, float cx, float cy)
        {
            float dot = 0, cross = 0;
            for (int k = 0; k < b.Count; k++)
            {
                float rx = x[b.First + k] - cx, ry = y[b.First + k] - cy;
                dot += b.qx[k] * rx + b.qy[k] * ry;
                cross += b.qx[k] * ry - b.qy[k] * rx;
            }
            return MathF.Atan2(cross, dot);
        }

        int SolveBodyCollisions()
        {
            foreach (var b in Bodies) Bounds(b);
            int collisions = 0;
            for (int a = 0; a < Bodies.Count; a++)
            for (int c = 0; c < Bodies.Count; c++)
            {
                if (a == c) continue;
                var A = Bodies[a];
                var B = Bodies[c];
                if (A.maxX < B.minX || A.minX > B.maxX || A.maxY < B.minY || A.minY > B.maxY) continue;
                for (int k = 0; k < A.Count; k++)
                {
                    int p = A.First + k;
                    if (x[p] < B.minX || x[p] > B.maxX || y[p] < B.minY || y[p] > B.maxY) continue;
                    if (!Contains(B, x[p], y[p])) continue;
                    PushOut(p, B);
                    collisions++;
                }
            }
            return collisions;
        }

        void Bounds(SoftBody b)
        {
            b.minX = b.minY = float.MaxValue;
            b.maxX = b.maxY = float.MinValue;
            for (int k = 0; k < b.Count; k++)
            {
                int i = b.First + k;
                b.minX = MathF.Min(b.minX, x[i]); b.maxX = MathF.Max(b.maxX, x[i]);
                b.minY = MathF.Min(b.minY, y[i]); b.maxY = MathF.Max(b.maxY, y[i]);
            }
        }

        /// <summary>
        ///     Particle p is inside ring B: push it out through B's nearest edge. The edge's two particles move the
        ///     other way, weighted by where along the edge the contact is, so momentum is conserved
        /// </summary>
        void PushOut(int p, SoftBody B)
        {
            int bestEdge = -1;
            float bestDistance = float.MaxValue, bestT = 0;
            for (int k = 0; k < B.Count; k++)
            {
                int e0 = B.First + k, e1 = B.First + (k + 1) % B.Count;
                float ex = x[e1] - x[e0], ey = y[e1] - y[e0];
                float len2 = ex * ex + ey * ey;
                if (len2 < 1e-12f) continue;
                float t = Math.Clamp(((x[p] - x[e0]) * ex + (y[p] - y[e0]) * ey) / len2, 0f, 1f);
                float dx = x[p] - (x[e0] + ex * t), dy = y[p] - (y[e0] + ey * t);
                float d = dx * dx + dy * dy;
                if (d < bestDistance) { bestDistance = d; bestEdge = k; bestT = t; }
            }
            if (bestEdge < 0) return;

            int i0 = B.First + bestEdge, i1 = B.First + (bestEdge + 1) % B.Count;
            float qx = x[i0] + (x[i1] - x[i0]) * bestT, qy = y[i0] + (y[i1] - y[i0]) * bestT;
            // Outward normal of a counter-clockwise edge: the right-hand perpendicular
            float nx = y[i1] - y[i0], ny = -(x[i1] - x[i0]);
            float nl = MathF.Sqrt(nx * nx + ny * ny);
            if (nl < 1e-9f) return;
            nx /= nl; ny /= nl;
            float c = (x[p] - qx) * nx + (y[p] - qy) * ny;  // negative: inside
            if (c >= 0) return;

            float wp = Weight(p), w0 = Weight(i0) * (1 - bestT), w1 = Weight(i1) * bestT;
            float denominator = wp + (1 - bestT) * w0 + bestT * w1;
            if (denominator < 1e-12f) return;
            float dl = -c / denominator;
            x[p] += wp * dl * nx; y[p] += wp * dl * ny;
            x[i0] -= w0 * dl * nx; y[i0] -= w0 * dl * ny;
            x[i1] -= w1 * dl * nx; y[i1] -= w1 * dl * ny;
        }

        int SolveStatics()
        {
            int collisions = 0;
            for (int i = 0; i < Count; i++)
            {
                if (Weight(i) == 0) continue;
                foreach (var s in Statics)
                {
                    if (!PenetrationDepth(s, x[i], y[i], out float nx, out float ny, out float depth)) continue;
                    x[i] += nx * depth;
                    y[i] += ny * depth;
                    // Friction on positions: cancel part of this substep's sliding along the surface
                    float mx = x[i] - px[i], my = y[i] - py[i];
                    float tangential = mx * -ny + my * nx;
                    float limit = Friction * depth;
                    float cancel = MathF.Abs(tangential) <= limit ? tangential : MathF.Sign(tangential) * limit;
                    x[i] -= -ny * cancel;
                    y[i] -= nx * cancel;
                    collisions++;
                }
            }
            return collisions;
        }

        /// <summary> Point inside a convex polygon: the face it is least deep behind, and how deep </summary>
        static bool PenetrationDepth(StaticPolygon s, float qx, float qy, out float nx, out float ny, out float depth)
        {
            nx = ny = depth = 0;
            float best = float.MinValue;
            int n = s.X.Length;
            for (int k = 0; k < n; k++)
            {
                int j = (k + 1) % n;
                float ex = s.X[j] - s.X[k], ey = s.Y[j] - s.Y[k];
                float l = MathF.Sqrt(ex * ex + ey * ey);
                float fx = ey / l, fy = -ex / l;
                float d = (qx - s.X[k]) * fx + (qy - s.Y[k]) * fy;
                if (d > 0) return false;
                if (d > best) { best = d; nx = fx; ny = fy; }
            }
            depth = -best;
            return true;
        }

        // ------------------------------------------------------------------ queries

        public int Nearest(float qx, float qy, float maxDistance)
        {
            int best = -1;
            float bestD2 = maxDistance * maxDistance;
            for (int i = 0; i < Count; i++)
            {
                float dx = x[i] - qx, dy = y[i] - qy, d2 = dx * dx + dy * dy;
                if (d2 < bestD2) { bestD2 = d2; best = i; }
            }
            return best;
        }

        public (float x, float y) Momentum()
        {
            float mx = 0, my = 0;
            for (int i = 0; i < Count; i++)
            {
                if (w[i] == 0) continue;
                mx += vx[i] / w[i];
                my += vy[i] / w[i];
            }
            return (mx, my);
        }
    }
}
