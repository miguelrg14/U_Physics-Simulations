// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace PhysicsSim.Mpm.Tests
{
    public class MpmTests
    {
        static readonly Matter[] All = { Matter.Jelly, Matter.Snow, Matter.Sand, Matter.Water, Matter.Clay };

        static Mpm Floating()
        {
            var sim = new Mpm { Gravity = 0f };
            return sim;
        }

        /// <summary> A disc of every material, spinning and drifting far from the walls </summary>
        static void Spinning(Mpm sim, Matter m, float spin, float2 drift)
        {
            var c = new float2(5f, 5f);
            Scenarios.Disc(sim, m, c, 1.2f);
            for (int i = 0; i < sim.Count; i++)
            {
                var p = sim[i];
                var r = p.X - c;
                p.V = drift + spin * new float2(-r.y, r.x);
                p.C = new float2x2(0f, -spin, spin, 0f);
                sim[i] = p;
            }
        }

        [Test]
        public void TransfersKeepMassAndMomentum()
        {
            foreach (var m in All)
            {
                using var sim = Floating();
                Spinning(sim, m, 2f, new float2(0.7f, 0.3f));
                float mass = sim.Mass(), l = sim.AngularMomentum(5f);
                var p = sim.Momentum();
                sim.Step(1e-3f);
                Assert.That(sim.GridMass(), Is.EqualTo(mass).Within(mass * 1e-5f), $"{m}: mass on the grid");
                sim.Run(0.3f);
                float dp = math.length(sim.Momentum() - p) / math.length(p), dl = math.abs(sim.AngularMomentum(5f) - l) / math.abs(l);
                Debug.Log($"MPM transfer {m}: momentum off by {dp:E2}, angular by {dl:E2} after 0.3 s");
                Assert.AreEqual(mass, sim.Mass(), mass * 1e-6f, $"{m}: mass");
                Assert.Less(dp, 1e-3f, $"{m}: linear momentum");
                Assert.Less(dl, 0.02f, $"{m}: angular momentum");
            }
        }

        [Test]
        public void ABlockInUniformMotionStaysAsItIs()
        {
            foreach (var m in All)
            {
                using var sim = Floating();
                var v = new float2(1.5f, 0.8f);
                Scenarios.Box(sim, m, new float2(2f, 2f), new float2(3.5f, 3f), v);
                var before = new List<float2>();
                for (int i = 0; i < sim.Count; i++) before.Add(sim[i].X);
                for (int s = 0; s < 500; s++) sim.Step(1e-3f);
                float worst = 0f, speed = 0f;
                for (int i = 0; i < sim.Count; i++)
                {
                    worst = math.max(worst, math.distance(sim[i].X, before[i] + v * 0.5f));
                    speed = math.max(speed, math.distance(sim[i].V, v));
                }
                Assert.Less(worst, 2e-3f, $"{m}: drifted out of shape");
                Assert.Less(speed, 5e-3f, $"{m}: velocity changed");
            }
        }

        static float SpinKept(bool apic)
        {
            using var sim = Floating();
            sim.Apic = apic;
            Spinning(sim, Matter.Jelly, 2f, 0f);
            float Measure()
            {
                double l = 0, inertia = 0;
                for (int i = 0; i < sim.Count; i++)
                {
                    var p = sim[i];
                    var r = p.X - 5f;
                    l += r.x * p.V.y - r.y * p.V.x;
                    inertia += math.lengthsq(r);
                }
                return (float)(l / inertia);
            }
            float start = Measure();
            sim.Run(1.5f);
            return Measure() / start;
        }

        [Test]
        public void ApicKeepsASpinThatPicLoses()
        {
            float apic = SpinKept(true), pic = SpinKept(false);
            Debug.Log($"MPM spin kept after 1.5 s: APIC {apic:P1}, PIC {pic:P1}");
            Assert.Greater(apic, 0.95f);
            Assert.Less(pic, apic - 0.15f);
        }

        /// <summary> An elastic column the width of the box, so that it can only move up and down </summary>
        static Mpm Column(float height, out Law law)
        {
            var sim = new Mpm(8, 40) { BoxFriction = 0f };
            law = Law.Elastic(Matter.Jelly, 1f, 2000f, 0.3f);
            sim.SetLaw(law);
            Scenarios.Box(sim, Matter.Jelly, 0f, new float2(1f, height));
            return sim;
        }

        static float MeanHeight(Mpm sim)
        {
            double y = 0;
            for (int i = 0; i < sim.Count; i++) y += sim[i].X.y;
            return (float)(y / sim.Count);
        }

        [Test]
        public void AColumnSquashesAsTheoryGives()
        {
            using var sim = Column(3f, out var law);
            float start = MeanHeight(sim);
            sim.Damping = 8f;
            sim.Run(4f);
            // Sideways it cannot move: strain ρ g (H − y) / (λ + 2μ), so the mean particle drops ρ g H² / (3M)
            float theory = 1f * 10f * 9f / (3f * (law.Lambda + 2f * law.Mu)), measured = start - MeanHeight(sim);
            Debug.Log($"MPM column: centre drops {measured:0.00000}, theory {theory:0.00000}");
            Assert.AreEqual(theory, measured, theory * 0.08f);
        }

        [Test]
        public void AColumnRingsWithThePeriodOfItsSoundSpeed()
        {
            using var sim = Column(3f, out var law);
            // Let go under gravity it swings about its squashed shape with period 4H / c
            float theory = 4f * 3f / math.sqrt((law.Lambda + 2f * law.Mu) / law.Density);
            var times = new List<float>();
            float t = 0f, previous = MeanHeight(sim), before = previous;
            while (t < 4f * theory)
            {
                sim.Step(5e-4f);
                t += 5e-4f;
                float now = MeanHeight(sim);
                if (previous > before && previous >= now && (times.Count == 0 || t - times[times.Count - 1] > theory * 0.6f)) times.Add(t);
                before = previous;
                previous = now;
            }
            Assert.GreaterOrEqual(times.Count, 2);
            float measured = (times[times.Count - 1] - times[0]) / (times.Count - 1);
            Debug.Log($"MPM column: period {measured:0.0000} s, theory {theory:0.0000} s");
            Assert.AreEqual(theory, measured, theory * 0.08f);
        }

        /// <summary> Sand poured from one spot onto a rough floor; the slope of the heap in degrees </summary>
        static float Heap(float angle)
        {
            using var sim = new Mpm { BoxFriction = 1f };
            sim.SetLaw(Law.Sand(1f, angle));
            var random = new System.Random(3);
            for (int pour = 0; pour < 150; pour++)
            {
                for (int k = 0; k < 14; k++)
                    sim.Add(Matter.Sand, new float2(4.75f + (float)random.NextDouble() * 0.5f, 3.2f + (float)random.NextDouble() * 0.2f), new float2(0f, -2f));
                sim.Run(0.04f);
            }
            sim.Run(1.5f);
            var top = new float[40];
            for (int i = 0; i < sim.Count; i++)
            {
                var x = sim[i].X;
                int c = math.clamp((int)(x.x / 0.25f), 0, 39);
                top[c] = math.max(top[c], x.y);
            }
            float peak = 0f;
            foreach (float y in top) peak = math.max(peak, y);
            // Least squares over the flanks, between 15 % and 75 % of the height
            float sum = 0f;
            for (int side = -1; side <= 1; side += 2)
            {
                double n = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
                for (int c = 0; c < 40; c++)
                {
                    double x = (c + 0.5) * 0.25 - 5;
                    if (x * side <= 0 || top[c] < 0.15f * peak || top[c] > 0.75f * peak) continue;
                    double a = math.abs(x);
                    n++; sx += a; sy += top[c]; sxx += a * a; sxy += a * top[c];
                }
                Assert.Greater(n, 2, "a flank to fit");
                sum += (float)math.degrees(math.atan(-(n * sxy - sx * sy) / (n * sxx - sx * sx)));
            }
            return sum / 2f;
        }

        [Test]
        public void SandRestsSteeperWithMoreFriction()
        {
            float low = Heap(22f), mid = Heap(33f), high = Heap(44f);
            Debug.Log($"MPM heap: friction angle 22, 33, 44 give slopes {low:0.0}, {mid:0.0}, {high:0.0} degrees");
            Assert.Greater(mid, low + 3f);
            Assert.Greater(high, mid + 2f);
            Assert.That(mid, Is.InRange(18f, 40f));
        }

        [Test]
        public void WaterAtRestIsFlatAndPresssesAsItsDepth()
        {
            using var sim = new Mpm { Damping = 1.5f };
            var law = Law.Water();
            law.Viscosity = 0.5f;
            sim.SetLaw(law);
            Scenarios.Box(sim, Matter.Water, 0f, new float2(10f, 2f));
            sim.Run(6f);
            var top = new float[20];
            float highest = 0f;
            double pressure = 0, depth = 0;
            int n = 0;
            for (int i = 0; i < sim.Count; i++)
            {
                var p = sim[i];
                int c = math.clamp((int)(p.X.x / 0.5f), 0, 19);
                top[c] = math.max(top[c], p.X.y);
                highest = math.max(highest, p.X.y);
            }
            float low = float.MaxValue, high = 0f;
            foreach (float y in top) { low = math.min(low, y); high = math.max(high, y); }
            float surface = (low + high) / 2f + sim.Spacing / 2f;
            for (int i = 0; i < sim.Count; i++)
            {
                var p = sim[i];
                if (p.X.y > 0.4f || p.X.x < 1f || p.X.x > 9f) continue;
                pressure += law.Bulk * (1f - p.Memory);
                depth += surface - p.X.y;
                n++;
            }
            float measured = (float)(pressure / n), theory = (float)(law.Density * 10f * depth / n);
            Debug.Log($"MPM water: surface between {low:0.000} and {high:0.000}, pressure near the floor {measured:0.00}, ρgh {theory:0.00}");
            Assert.Less(high - low, sim.Layout.Dx);
            Assert.AreEqual(theory, measured, theory * 0.12f);
        }

        /// <summary> Pieces a shape is in: cells of particles that touch, joined </summary>
        static int Pieces(Mpm sim)
        {
            float cell = sim.Spacing * 1.6f;
            var cells = new Dictionary<int2, int>();
            for (int i = 0; i < sim.Count; i++)
            {
                var k = (int2)(sim[i].X / cell);
                cells.TryGetValue(k, out int n);
                cells[k] = n + 1;
            }
            var seen = new HashSet<int2>();
            var open = new Stack<int2>();
            int pieces = 0;
            foreach (var start in cells.Keys)
            {
                if (!seen.Add(start)) continue;
                int size = 0;
                open.Push(start);
                while (open.Count > 0)
                {
                    var at = open.Pop();
                    size += cells[at];
                    for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        var next = at + new int2(x, y);
                        if (cells.ContainsKey(next) && seen.Add(next)) open.Push(next);
                    }
                }
                if (size > 8) pieces++;
            }
            return pieces;
        }

        /// <summary>
        ///     Throws a disc at a wall and returns how far it ends from its own shape: what is left of each particle's place
        ///     after the best turn and shift, over the radius
        /// </summary>
        static (int pieces, float lost) Thrown(Matter m)
        {
            using var sim = new Mpm();
            sim.Wall(new float2(7f, 0f), new float2(7f, 10f), 0.3f);
            Scenarios.Disc(sim, m, new float2(5f, 4f), 0.9f, new float2(14f, 0f));
            var rest = new float2[sim.Count];
            float2 centre = 0f;
            for (int i = 0; i < sim.Count; i++) centre += rest[i] = sim[i].X;
            centre /= sim.Count;
            // No sorting, so that each particle keeps its number
            for (float left = 1.6f; left > 1e-6f;) left -= sim.StepStable(left);

            float2 mean = 0f;
            for (int i = 0; i < sim.Count; i++) mean += sim[i].X;
            mean /= sim.Count;
            double along = 0, across = 0;
            for (int i = 0; i < sim.Count; i++)
            {
                float2 a = rest[i] - centre, b = sim[i].X - mean;
                along += math.dot(a, b);
                across += a.x * b.y - a.y * b.x;
            }
            float angle = (float)Math.Atan2(across, along), c = math.cos(angle), s = math.sin(angle);
            double error = 0;
            for (int i = 0; i < sim.Count; i++)
            {
                float2 a = rest[i] - centre;
                error += math.distancesq(sim[i].X - mean, new float2(c * a.x - s * a.y, s * a.x + c * a.y));
            }
            return (Pieces(sim), (float)Math.Sqrt(error / sim.Count) / 0.9f);
        }

        [Test]
        public void SnowBreaksAndJellyDoesNot()
        {
            var (snow, lostSnow) = Thrown(Matter.Snow);
            var (jelly, lostJelly) = Thrown(Matter.Jelly);
            Debug.Log($"MPM throw: snow in {snow} pieces, {lostSnow:P0} out of shape; jelly in {jelly}, {lostJelly:P0}");
            Assert.AreEqual(1, jelly, "jelly stays whole");
            Assert.Less(lostJelly, 0.2f, "jelly comes back to its shape");
            Assert.Greater(lostSnow, 2.5f * lostJelly, "snow does not come back");
        }

        static void Sound(Mpm sim, string where)
        {
            for (int i = 0; i < sim.Count; i++)
            {
                var p = sim[i];
                Assert.IsTrue(math.all(math.isfinite(p.X)) && math.all(math.isfinite(p.V)) && math.all(math.isfinite(p.Stress)), $"{where}: particle {i} is not a number");
                Assert.IsTrue(math.all(p.X >= 0f) && math.all(p.X <= sim.Layout.Size), $"{where}: particle {i} left the box");
            }
        }

        [Test]
        public void EverySceneRunsTwentySecondsInsideTheBox()
        {
            foreach (Scenario s in Enum.GetValues(typeof(Scenario)))
            {
                using var sim = new Mpm();
                Scenarios.Load(sim, s);
                int count = sim.Count, steps = 0;
                Assert.Greater(count, 500, s.ToString());
                for (int frame = 0; frame < 1200; frame++)
                {
                    Scenarios.Animate(sim, s, sim.Time);
                    steps += sim.Run(1f / 60f);
                    if (frame % 200 == 199) Sound(sim, s.ToString());
                }
                Debug.Log($"MPM scene {s}: {count} particles, {steps / 1200f:0.0} steps a frame");
                Assert.AreEqual(count, sim.Count);
            }
        }

        /// <summary> The ends of the sliders: the step must shrink enough for the stiffest matter under the most weight </summary>
        [TestCase(2.5f, 20f, 15f)]
        [TestCase(0.3f, 20f, 0f)]
        public void EverySceneStaysSoundAtTheEndsOfTheSliders(float stiffness, float gravity, float hardening)
        {
            foreach (Scenario s in Enum.GetValues(typeof(Scenario)))
            {
                using var sim = new Mpm();
                Scenarios.Load(sim, s);
                sim.SetLaw(Law.Jelly(stiffness)); sim.SetLaw(Law.Snow(stiffness, hardening)); sim.SetLaw(Law.Sand(stiffness));
                sim.SetLaw(Law.Water(stiffness)); sim.SetLaw(Law.Clay(stiffness));
                sim.Gravity = new float2(0f, -gravity);
                float before = sim.Energy();
                for (int frame = 0; frame < 480; frame++)
                {
                    Scenarios.Animate(sim, s, sim.Time);
                    sim.Run(1f / 60f);
                    if (frame % 60 == 59) Sound(sim, s + " x" + stiffness);
                }
                float fastest = 0f;
                for (int i = 0; i < sim.Count; i++) fastest = math.max(fastest, math.length(sim[i].V));
                Debug.Log($"MPM ends, {s} x{stiffness}: fastest {fastest:0.0}, energy {before:0} to {sim.Energy():0}");
                Assert.Less(fastest, 30f, s.ToString());
            }
        }

        static Particle[] Copy(Mpm sim)
        {
            var all = new Particle[sim.Count];
            for (int i = 0; i < all.Length; i++) all[i] = sim[i];
            return all;
        }

        [Test]
        public void SerialAndParallelAgreeToTheBit()
        {
            using var a = new Mpm { Parallel = false };
            using var b = new Mpm { Parallel = true };
            foreach (var sim in new[] { a, b }) { Scenarios.Load(sim, Scenario.Beach); sim.Run(0.4f); }
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].X, b[i].X);
                Assert.AreEqual(a[i].V, b[i].V);
                Assert.AreEqual(a[i].Stress, b[i].Stress);
            }
        }

        [Test]
        public void BurstAgreesWithPlainCSharp()
        {
            using var sim = new Mpm();
            Scenarios.Box(sim, Matter.Jelly, new float2(0f, 0f), new float2(1.5f, 1f), new float2(-1f, -2f));
            Scenarios.Box(sim, Matter.Water, new float2(1.5f, 0f), new float2(3f, 1f), new float2(0.5f, -1f));
            Scenarios.Box(sim, Matter.Sand, new float2(0.2f, 1f), new float2(2.6f, 2f), new float2(0f, -3f));
            sim.Run(0.1f); // some deformation and stress to carry
            var reference = Copy(sim);
            Reference.Step(reference, sim, 1e-3f);
            sim.Step(1e-3f);
            float x = 0f, v = 0f, f = 0f, stress = 0f;
            for (int i = 0; i < sim.Count; i++)
            {
                var p = sim[i];
                var q = reference[i];
                x = math.max(x, math.distance(p.X, q.X));
                v = math.max(v, math.distance(p.V, q.V));
                f = math.max(f, math.cmax(math.abs(p.F.c0 - q.F.c0)) + math.cmax(math.abs(p.F.c1 - q.F.c1)));
                stress = math.max(stress, math.cmax(math.abs(p.Stress - q.Stress)));
            }
            Debug.Log($"MPM reference: worst difference in position {x:E1}, velocity {v:E1}, F {f:E1}, stress {stress:E1}");
            Assert.Less(x, 1e-5f);
            Assert.Less(v, 2e-3f);
            Assert.Less(f, 1e-4f);
            Assert.Less(stress, 0.1f);
        }

        [Test]
        public void SteppingMakesNoGarbage()
        {
            using var sim = new Mpm();
            Scenarios.Load(sim, Scenario.Beach);
            sim.Run(0.05f);
            Assert.That(() =>
            {
                Scenarios.Animate(sim, Scenario.Beach, sim.Time);
                sim.Sort();
                sim.StepStable(1f / 60f);
            }, Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void PaintedWallsHoldAndSolidsPush()
        {
            using var sim = new Mpm();
            // From side to side, so that nothing can go round it
            sim.Wall(new float2(-0.5f, 3f), new float2(10.5f, 3f), 0.15f);
            Scenarios.Box(sim, Matter.Sand, new float2(2f, 3.5f), new float2(4f, 4.5f));
            Scenarios.Box(sim, Matter.Water, new float2(6f, 0f), new float2(8f, 0.5f));
            sim.Run(2f);
            for (int i = 0; i < sim.Count; i++)
                if (sim[i].Matter == Matter.Sand) Assert.Greater(sim[i].X.y, 3f, "sand went through the wall");

            // A ball swept through the water leaves none inside it
            var at = new float2(5.5f, 0.3f);
            for (int step = 0; step < 1500; step++)
            {
                at.x += 2e-3f;
                sim.ClearSolids();
                sim.AddSolid(new Capsule { A = at, B = at, Radius = 0.4f, Velocity = new float2(2f, 0f) });
                sim.Step(1e-3f);
            }
            for (int i = 0; i < sim.Count; i++) Assert.Greater(math.distance(sim[i].X, at), 0.37f, "particle inside the ball");

            int before = sim.Count;
            Assert.AreEqual(before - sim.Remove(new float2(3f, 3.4f), 0.5f), sim.Count);
            Assert.Less(sim.Count, before);
        }

        [Test]
        public void DecompositionPutsFBackTogether()
        {
            var random = new Unity.Mathematics.Random(7);
            for (int k = 0; k < 2000; k++)
            {
                var f = new float2x2(random.NextFloat2(-2f, 2f), random.NextFloat2(-2f, 2f));
                MatterMath.Svd(f, out var u, out var s, out var v);
                var back = math.mul(new float2x2(u.c0 * s.x, u.c1 * s.y), math.transpose(v));
                Assert.Less(math.cmax(math.abs(back.c0 - f.c0)) + math.cmax(math.abs(back.c1 - f.c1)), 1e-4f);
                Assert.AreEqual(1f, math.determinant(u), 1e-4f);
                Assert.AreEqual(1f, math.determinant(v), 1e-4f);
            }
        }
    }
}
