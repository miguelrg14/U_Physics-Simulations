// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace PhysicsSim.Afloat.Tests
{
    public class AfloatTests
    {
        const float Dt = 1f / 120f, Water = Sea.Density * Sea.G;

        static void Run(Body b, Sea sea, float seconds, float dt = Dt, Vector3 wind = default, Action<float> each = null)
        {
            for (int i = 0; i < Mathf.RoundToInt(seconds / dt); i++) { each?.Invoke(i * dt); sea.Time += dt; b.Step(sea, dt, wind); }
        }

        /// <summary> A solid held still with its origin at a height: what does the water do to it? </summary>
        static Body Held(Solid solid, float y, float heel = 0f)
        {
            var b = new Body(solid, 1000f, Vector3.zero) { Held = true }.Place(new Vector3(0f, y, 0f), 0f, heel);
            b.Step(new Sea(), Dt);
            return b;
        }

        static Vector3 CentreOfPush(Body b) => new Vector3(b.Position.x + b.BuoyancyMoment.z / b.Buoyancy.y, 0f, b.Position.z - b.BuoyancyMoment.x / b.Buoyancy.y);

        [Test]
        public void TheWaterPushesWithTheWeightOfWhatIsDisplaced_Box()
        {
            var box = Solid.Box(new Vector3(2f, 1f, 3f));
            foreach (float draught in new[] { 0.13f, 0.5f, 0.91f })
            {
                var b = Held(box, 0.5f - draught);
                Assert.That(b.Buoyancy.y, Is.EqualTo(Water * 2f * 3f * draught).Within(0.01).Percent);
                Assert.That(Mathf.Abs(b.Buoyancy.x) + Mathf.Abs(b.Buoyancy.z), Is.LessThan(0.5f)); Assert.That(b.BuoyancyMoment.magnitude, Is.LessThan(1f));
            }
            // Right under: the whole of it, whatever the depth
            Assert.That(Held(box, -7f, 0.7f).Buoyancy.y, Is.EqualTo(Water * 6f).Within(0.02).Percent);
        }

        [Test]
        public void TheWaterPushesWithTheWeightOfWhatIsDisplaced_Ball()
        {
            var ball = Solid.Ball(1f, 96, 64);
            foreach (float draught in new[] { 0.4f, 1f, 1.7f })
            {
                var b = Held(ball, 1f - draught);
                float cap = Mathf.PI * draught * draught * (3f - draught) / 3f;
                TestContext.WriteLine($"draught {draught}: {b.Buoyancy.y / Water:F4} m3, the cap is {cap:F4}");
                Assert.That(b.Buoyancy.y, Is.EqualTo(Water * cap).Within(0.4).Percent);
            }
        }

        [Test]
        public void TheWaterPushesWithTheWeightOfWhatIsDisplaced_TurnedBox()
        {
            // Only a corner in the water: a prism whose section is a right triangle
            const float angle = 0.5f, h = 0.3f, length = 2f;
            float s = Mathf.Sin(angle), c = Mathf.Cos(angle), lowest = -(0.5f * s + 0.5f * c);
            var b = Held(Solid.Box(new Vector3(1f, 1f, length)), -lowest - h, angle);
            float volume = h * h / (2f * s * c) * length;
            Assert.That(b.Buoyancy.y, Is.EqualTo(Water * volume).Within(0.02).Percent);
            // Its centre: a third of the way from the corner to each end of the water line
            float corner = 0.5f * c - 0.5f * s, x = corner + (-h * c / s + h * s / c) / 3f;
            Assert.That(CentreOfPush(b).x, Is.EqualTo(x).Within(0.001f));
        }

        [Test]
        public void ABoxSettlesAtTheDraughtOfItsDensity()
        {
            var box = Fleet.NewBox(new Vector3(2f, 1f, 3f), 0.6f); box.Radiation = 2f; box.Position += Vector3.up * 0.3f;
            Run(box, new Sea(), 20f);
            float draught = 0.5f - box.Position.y;
            TestContext.WriteLine($"draught {draught:F4} m");
            Assert.That(draught, Is.EqualTo(0.6f).Within(0.002f));
            var boat = Fleet.NewFishing(); float before = boat.Origin.y; Run(boat, new Sea(), 10f);
            Assert.That(boat.Origin.y, Is.EqualTo(before).Within(0.01f)); Assert.That(Mathf.Abs(boat.Heel) + Mathf.Abs(boat.Trim), Is.LessThan(0.005f));
        }

        [Test]
        public void MetacentricHeight_IsWaterLineInertiaOverVolumeMinusBG()
        {
            const float beam = 2f, height = 1f, long_ = 5f, density = 0.5f, gravity = -0.1f;
            var box = Solid.Box(new Vector3(beam, height, long_));
            float draught = density * height, volume = beam * long_ * draught, bg = gravity - (-height / 2f + draught / 2f);
            var upright = Fleet.Upright(box, -height / 2f + draught);
            Assert.That(upright.WaterArea, Is.EqualTo(beam * long_).Within(0.001f));
            Assert.That(upright.InertiaRoll, Is.EqualTo(long_ * beam * beam * beam / 12f).Within(0.001f));
            float gm = upright.InertiaRoll / upright.Volume - bg;
            Assert.That(gm, Is.EqualTo(beam * beam / (12f * draught) - bg).Within(0.001f));
            const float tip = 0.02f;
            float measured = Heeled.At(box, new Vector3(0f, gravity, 0f), volume, tip).Arm / Mathf.Sin(tip);
            TestContext.WriteLine($"GM {gm:F4} m, from the righting arm {measured:F4} m");
            Assert.That(measured, Is.EqualTo(gm).Within(0.5).Percent);
        }

        /// <summary> Righting arm of a prism from the section alone: cut a rectangle by a line, shoelace </summary>
        static float SectionArm(float beam, float height, float gravity, float area, float heel)
        {
            float c = Mathf.Cos(heel), s = Mathf.Sin(heel);
            var corners = new[] { new Vector2(-beam / 2f, -height / 2f), new Vector2(beam / 2f, -height / 2f), new Vector2(beam / 2f, height / 2f), new Vector2(-beam / 2f, height / 2f) };
            for (int i = 0; i < 4; i++) { float x = corners[i].x, y = corners[i].y - gravity; corners[i] = new Vector2(x * c + y * s, -x * s + y * c); }
            float a = -5f, b = 5f, cx = 0f;
            for (int turn = 0; turn < 50; turn++)
            {
                float level = (a + b) / 2f; var wet = new List<Vector2>();
                for (int i = 0; i < 4; i++)
                {
                    Vector2 p = corners[i], q = corners[(i + 1) % 4];
                    if (p.y < level) wet.Add(p);
                    if (p.y < level != q.y < level) wet.Add(new Vector2(p.x + (q.x - p.x) * (level - p.y) / (q.y - p.y), level));
                }
                float twice = 0f, mx = 0f;
                for (int i = 0; i < wet.Count; i++) { Vector2 p = wet[i], q = wet[(i + 1) % wet.Count]; float k = p.x * q.y - q.x * p.y; twice += k; mx += (p.x + q.x) * k; }
                if (twice / 2f < area) a = level; else b = level;
                cx = twice > 1e-6f ? mx / (3f * twice) : 0f;
            }
            return cx;
        }

        [Test]
        public void TheRightingArmOfABox_IsThatOfTheCutSection()
        {
            const float beam = 2f, height = 1f, long_ = 5f, density = 0.55f, gravity = -0.05f;
            var box = Solid.Box(new Vector3(beam, height, long_)); float worst = 0f;
            for (int degrees = 5; degrees <= 85; degrees += 5)
            {
                float heel = degrees * Mathf.Deg2Rad;
                float arm = Heeled.At(box, new Vector3(0f, gravity, 0f), beam * height * long_ * density, heel).Arm;
                worst = Mathf.Max(worst, Mathf.Abs(arm - SectionArm(beam, height, gravity, beam * height * density, heel)));
            }
            TestContext.WriteLine($"worst difference {worst * 1000f:F3} mm");
            Assert.That(worst, Is.LessThan(0.001f));
        }

        [Test]
        public void TheRollPeriodIsThatOfItsMetacentre()
        {
            const float beam = 2f, height = 1f, long_ = 5f, density = 0.5f;
            var b = Fleet.NewBox(new Vector3(beam, height, long_), density);
            b.Pressure = b.Suction = b.Radiation = b.Friction = b.Slam = 0f;
            float k2 = b.Inertia.z * (1f + b.AddedSpin.z) / b.Mass;
            float draught = density * height, gm = beam * beam / (12f * draught) - (height / 2f - draught / 2f);
            float theory = 2f * Mathf.PI * Mathf.Sqrt(k2 / (Sea.G * gm));
            b.Place(b.Origin, 0f, 0.05f);
            var crossings = new List<float>(); float last = b.Heel;
            Run(b, new Sea(), 20f, Dt, default, t => { float now = b.Heel; if (last > 0f && now <= 0f) crossings.Add(t - Dt * now / (now - last)); last = now; });
            float period = (crossings[crossings.Count - 1] - crossings[0]) / (crossings.Count - 1);
            TestContext.WriteLine($"period {period:F3} s, theory {theory:F3} s (GM {gm:F3} m, added inertia {b.AddedSpin.z * 100f:F0} %)");
            Assert.That(period, Is.EqualTo(theory).Within(1.5).Percent);
        }

        [Test]
        public void ASquareLogFloatsAtTheAngleOfItsDensity()
        {
            foreach (float density in new[] { 0.15f, 0.23f, 0.5f })
            {
                // Flat below 0.211; then tan² θ = 12 ρ (1 - ρ) - 2 up to 0.281; on its edge around a half
                float theory = density < 0.2113f ? 0f : density < 0.28f ? Mathf.Atan(Mathf.Sqrt(12f * density * (1f - density) - 2f)) : Mathf.PI / 4f;
                var log = Fleet.NewBox(new Vector3(0.8f, 0.8f, 4f), density, "Log"); log.Radiation = 2.5f;
                log.Place(log.Origin, 0f, 0.09f);
                Run(log, new Sea(), 60f);
                float angle = Mathf.Abs(log.Heel);
                TestContext.WriteLine($"density {density}: {angle * Mathf.Rad2Deg:F2} degrees, theory {theory * Mathf.Rad2Deg:F2}");
                Assert.That(angle * Mathf.Rad2Deg, Is.EqualTo(theory * Mathf.Rad2Deg).Within(0.6f));
            }
        }

        [Test]
        public void TheHeightOfTheWavesIsFoundWhereItIsAsked()
        {
            var sea = Sea.Make(40f, 2.2f, 0.4f, 0.9f, 1.1f); sea.Time = 37.3f;
            var random = new System.Random(3); float worst = 0f, naive = 0f;
            for (int i = 0; i < 2000; i++)
            {
                Vector3 p = sea.Surface((float)random.NextDouble() * 80f - 40f, (float)random.NextDouble() * 80f - 40f);
                worst = Mathf.Max(worst, Mathf.Abs(sea.Height(p.x, p.z) - p.y));
                naive = Mathf.Max(naive, Mathf.Abs(sea.Surface(p.x, p.z).y - p.y));
            }
            TestContext.WriteLine($"worst error {worst * 1000f:F2} mm; without undoing the sideways motion {naive * 1000f:F0} mm");
            Assert.That(worst, Is.LessThan(0.004f)); Assert.That(naive, Is.GreaterThan(0.1f));
        }

        [Test]
        public void WithoutWindOrEngine_TheEnergyOnlyGoesDown()
        {
            var sea = new Sea();
            foreach (var boat in new[] { Fleet.NewFishing(), Fleet.NewBarge(), Fleet.NewBox(new Vector3(1f, 1f, 2f), 0.4f) })
            {
                boat.Place(boat.Origin + Vector3.up * 0.3f, 0f, 0.5f);
                float rest = 0f, start = boat.Energy(), least = start, rise = 0f;
                Run(boat, sea, 25f, Dt, default, t => { float e = boat.Energy(); rise = Mathf.Max(rise, e - least); least = Mathf.Min(least, e); });
                rest = boat.Energy();
                TestContext.WriteLine($"{boat.Name}: {start - rest:F0} J lost, largest rise {rise:F0} J");
                Assert.That(rest, Is.LessThan(start)); Assert.That(rise, Is.LessThan((start - rest) * 0.02f));
            }
        }

        [Test]
        public void ATankFillsInTheTimeOfTheOrificeLaw()
        {
            const float area = 6f, hole = 0.1f, head = 1f, up = 0.8f;
            var tank = new Body(Solid.Box(new Vector3(2.2f, 2.2f, 3.2f)), 1000f, Vector3.zero) { Held = true };
            var inside = new Compartment { Space = Solid.Box(new Vector3(2f, 2f, 3f)), Hole = new Vector3(0f, -1f, 0f), HoleArea = hole, HatchArea = 0f };
            tank.Compartments.Add(inside);
            var sea = new Sea(); float took = 0f;
            while (inside.Water < area * up && took < 200f) { tank.Step(sea, Dt); took += Dt; }
            float theory = 2f * area / (0.6f * hole * Mathf.Sqrt(2f * Sea.G)) * (Mathf.Sqrt(head) - Mathf.Sqrt(head - up));
            TestContext.WriteLine($"filled to {up} m in {took:F2} s, theory {theory:F2} s");
            Assert.That(took, Is.EqualTo(theory).Within(1).Percent);
        }

        [Test]
        public void WithBulkheadsItStaysAfloat_WithoutThemItSinks()
        {
            float Freeboard(Body b) { float high = float.MinValue; for (int i = -4; i <= 4; i++) high = Mathf.Max(high, b.ToWorld(new Vector3(0f, b.Lines.Depth, i * 1.9f)).y); return high; }
            var sea = new Sea(); float[] left = new float[2];
            foreach (int count in new[] { 4, 1 })
            {
                var b = Fleet.NewCoaster(count); b.Bed = -9f;
                Fleet.Hole(b, 0.45f, 0.3f);
                Run(b, sea, 200f, 1f / 60f);
                left[count == 4 ? 0 : 1] = Freeboard(b);
                TestContext.WriteLine($"{count} compartments: {(b.TotalMass - b.Mass) / 1000f:F1} t of water, highest deck at {Freeboard(b):F2} m");
            }
            Assert.That(left[0], Is.GreaterThan(0.3f)); Assert.That(left[1], Is.LessThan(-2f));
        }

        [Test]
        public void TheDinghyCannotSailIntoTheWind_ButGetsThereByTacking()
        {
            const float from = 0.4f; var wind = Fleet.Wind(6f, from); var sea = new Sea();
            var mark = new Vector3(Mathf.Sin(from), 0f, Mathf.Cos(from)) * 60f;
            float Windward(Body b) => Vector3.Dot(b.Position, mark.normalized);

            var head = Fleet.NewDinghy(); head.Place(head.Origin, from);
            Run(head, sea, 30f, Dt, wind, t => { Pilot.Steer(head, from); Pilot.Trim(head, wind); });
            TestContext.WriteLine($"straight at it: {Windward(head):F1} m in 30 s");
            Assert.That(Windward(head), Is.LessThan(1f));

            var boat = Fleet.NewDinghy(); boat.Place(boat.Origin, from + 1f); var pilot = new Pilot();
            float took = 0f, near = float.MaxValue, fastest = 0f;
            while (took < 200f && near > 4f)
            {
                pilot.Sail(boat, mark, from, wind, Dt); boat.Step(sea, Dt, wind); took += Dt;
                near = Vector3.ProjectOnPlane(mark - boat.Position, Vector3.up).magnitude; fastest = Mathf.Max(fastest, boat.Speed);
            }
            TestContext.WriteLine($"the mark 60 m to windward in {took:F0} s with {pilot.Tacks} tacks, {fastest:F1} m/s at most, {near:F1} m away");
            Assert.That(near, Is.LessThanOrEqualTo(4f)); Assert.That(pilot.Tacks, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void ItsTopSpeedIsWhereThrustEqualsDrag()
        {
            var sea = new Sea(); var boat = Fleet.NewFishing(); boat.Throttle = 1f;
            Run(boat, sea, 60f);
            float top = boat.Speed;
            // Tow the same hull, at the same trim, at other speeds
            boat.Held = true;
            float a = 0.5f, b = 7.9f;
            for (int i = 0; i < 24; i++)
            {
                float v = (a + b) / 2f; boat.Velocity = boat.Forward * v; boat.Step(sea, Dt); boat.Step(sea, Dt);
                if (boat.ThrustAt(v) > -Vector3.Dot(boat.Drag, boat.Forward)) a = v; else b = v;
            }
            TestContext.WriteLine($"top speed {top:F2} m/s, thrust meets drag at {a:F2} m/s ({boat.ThrustAt(a):F0} N)");
            Assert.That(top, Is.EqualTo(a).Within(2).Percent); Assert.That(top, Is.InRange(3f, 6f));
        }

        [Test]
        public void TheRudderTurnsIt_AndTheStormDoesNotCapsizeItHeadOn()
        {
            var boat = Fleet.NewFishing(); boat.Throttle = 0.8f; boat.Helm = 1f;
            var sea = new Sea(); Run(boat, sea, 8f);
            Assert.That(Pilot.Around(boat.Yaw), Is.GreaterThan(0.5f));
            var storm = Sea.Make(38f, 1.8f, 0f, 0.6f, 0.2f); var other = Fleet.NewFishing(); other.Place(other.Origin, Mathf.PI);
            float roll = 0f;
            Run(other, storm, 40f, Dt, default, t => { Pilot.HeadToSea(other, 0f); roll = Mathf.Max(roll, Mathf.Abs(other.Heel)); });
            TestContext.WriteLine($"head to sea: rolls {roll * Mathf.Rad2Deg:F0} degrees at most, off course {Mathf.Abs(Pilot.Around(other.Yaw - Mathf.PI)) * Mathf.Rad2Deg:F0}");
            Assert.That(roll, Is.LessThan(0.5f)); Assert.That(Mathf.Abs(Pilot.Around(other.Yaw - Mathf.PI)), Is.LessThan(0.5f));
        }
    }
}
