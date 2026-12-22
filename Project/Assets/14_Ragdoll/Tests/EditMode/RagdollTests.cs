// Miguel Rodríguez Gallego
using System;
using NUnit.Framework;
using UnityEngine;
using PhysicsSim.Collision3D;

namespace PhysicsSim.Ragdoll.Tests
{
    public class RagdollTests
    {
        const float Dt = 1f / 120f;

        static World Floor() { var w = new World { Sleeping = false }; w.Add(Shape.Box(new Vector3(60f, 1f, 60f)), new Vector3(0f, -0.5f, 0f), Quaternion.identity, 0f).Friction = 0.9f; return w; }

        static void Run(Doll d, float seconds, Action<float> each = null)
        {
            for (int i = 0; i < Mathf.RoundToInt(seconds / Dt); i++) { each?.Invoke(i * Dt); d.Think(Dt); d.World.Step(Dt); }
        }

        /// <summary> Does it stay up after a blow? </summary>
        static bool Holds(Vector3 blow, bool steps = true)
        {
            var d = new Doll(Floor(), Vector3.zero) { Crane = false, Steps = steps }; Run(d, 1f); d.Blow(Part.Chest, blow); bool up = true;
            Run(d, 3f, _ => up &= d.Mood != Mood.Falling);
            return up;
        }

        [Test]
        public void ItStandsStill_AndTheFloorCarriesItsWeight()
        {
            var d = new Doll(Floor(), Vector3.zero); Run(d, 3f); float push = 0f, sway = 0f; Vector3 at = d.Centre;
            Run(d, 1f, _ => { foreach (var c in d.World.Contacts) for (int i = 0; i < c.Count; i++) push += c.Points[i].Push; sway = Mathf.Max(sway, (d.Centre - at).magnitude); });
            Assert.That(d.Mood, Is.EqualTo(Mood.Standing)); Assert.That(d.Taken, Is.Zero); Assert.That(sway, Is.LessThan(0.005f));
            Assert.That(push / 120f / (Dt / d.World.Substeps), Is.EqualTo(d.Mass * 9.81f).Within(3).Percent);
        }

        [Test]
        public void ASmallPushIsTakenWithTheAnkles_ABiggerOneWithAStep()
        {
            var d = new Doll(Floor(), Vector3.zero); Run(d, 1f); d.Blow(Part.Chest, Vector3.forward * 15f); Run(d, 3f);
            Assert.That(d.Mood, Is.EqualTo(Mood.Standing)); Assert.That(d.Taken, Is.Zero);
            for (int k = 0; k < 8; k++) { float a = k * Mathf.PI / 4f; Assert.That(Holds(new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 30f), $"from {k * 45} degrees"); }
            Assert.That(Holds(Vector3.forward * 50f)); Assert.That(Holds(Vector3.forward * 50f, false), Is.False, "with its feet planted");
        }

        [Test]
        public void ItWalksAtThePaceItIsAskedFor()
        {
            foreach (float pace in new[] { 0.4f, 0.8f })
            {
                var d = new Doll(Floor(), Vector3.zero); Run(d, 1f); d.Wish = new Vector3(0f, 0f, pace); Run(d, 7f); Vector3 from = d.Centre; Run(d, 6f, _ => Assert.That(d.Mood, Is.Not.EqualTo(Mood.Falling)));
                float speed = (d.Centre.z - from.z) / 6f; TestContext.WriteLine($"asked {pace:F1}, went {speed:F2} m/s"); Assert.That(speed, Is.EqualTo(pace).Within(5).Percent); Assert.That(Mathf.Abs(d.Centre.x), Is.LessThan(0.4f));
                d.Wish = Vector3.zero; Run(d, 4f); Assert.That(d.Speed.magnitude, Is.LessThan(0.15f)); Assert.That(d.Mood, Is.EqualTo(Mood.Standing).Or.EqualTo(Mood.Stepping));
            }
        }

        [Test]
        public void ItTurnsWhileItWalks()
        {
            var d = new Doll(Floor(), Vector3.zero); Run(d, 1f);
            Run(d, 10f, t => { d.Heading = 0.6f * t; d.Wish = new Vector3(Mathf.Sin(d.Heading), 0f, Mathf.Cos(d.Heading)) * 0.7f; Assert.That(d.Mood, Is.Not.EqualTo(Mood.Falling)); });
            Vector3 f = d[Part.Pelvis].Rotation * Vector3.forward; Assert.That(Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 6f * Mathf.Rad2Deg)), Is.LessThan(20f));
        }

        [Test]
        public void InATrain_ItLeansAndSteps_WhereFeetPlantedFall()
        {
            bool Rides(bool steps)
            {
                var d = new Doll(Floor(), Vector3.zero) { Steps = steps, Crane = false }; bool up = true; Run(d, 1f);
                Run(d, 10f, t => { float a = t < 3f ? 1f : t < 5f ? 0f : t < 8f ? -1f : 0f; d.World.Gravity = new Vector3(0f, -9.81f, -a); up &= d.Mood != Mood.Falling; });
                return up;
            }
            Assert.That(Rides(true)); Assert.That(Rides(false), Is.False);
        }

        [Test]
        public void ItFallsWhenThePushIsTooMuch_AndTheCraneSetsItUpAgain()
        {
            var d = new Doll(Floor(), Vector3.zero); Run(d, 1f); d.Blow(Part.Chest, new Vector3(0.7f, 0f, 0.7f) * 150f); bool fell = false, stood = false;
            Run(d, 9f, _ => { fell |= d.Mood == Mood.Falling; stood |= fell && d.Mood == Mood.Standing; });
            Assert.That(fell); Assert.That(stood); Assert.That(d.Centre.y, Is.GreaterThan(0.85f));
        }

        [Test]
        public void CoveringItself_SparesTheHead()
        {
            float Head(Vector3 way, bool covers)
            {
                float sum = 0f;
                for (int i = 0; i < 4; i++) { var d = new Doll(Floor(), Vector3.zero) { Crane = false, Covers = covers }; Run(d, 0.5f); d.Blow(Part.Chest, way * (130f + 12f * i)); if (!covers) d.Limp = true; Run(d, 2.5f); sum += d.HeadHit / 4f; }
                return sum;
            }
            foreach (var way in new[] { Vector3.forward, Vector3.back }) { float limp = Head(way, false), covers = Head(way, true); TestContext.WriteLine($"{(way.z > 0f ? "forwards" : "backwards")}: limp {limp:F1} m/s, covering {covers:F1} m/s"); Assert.That(covers, Is.LessThan(limp * 0.9f)); }
        }

        [Test]
        public void DownTheStairs_NothingComesApart_NorBendsTheWrongWay()
        {
            var w = new World { Sleeping = false };
            for (int i = 0; i < 12; i++) w.Add(Shape.Box(new Vector3(6f, 0.18f * (11 - i) + 1f, i == 0 ? 3f : i == 11 ? 12f : 0.3f)), new Vector3(0f, (0.18f * (11 - i) - 1f) / 2f, i == 0 ? -1.35f : i == 11 ? 3.15f + 6f : 0.3f * i), Quaternion.identity, 0f);
            var d = new Doll(w, new Vector3(0f, 1.98f, -0.2f)) { Limp = true }; d.Blow(Part.Chest, new Vector3(20f, 0f, 200f)); float gap = 0f, wrong = 0f;
            Run(d, 4f, _ => { foreach (var j in d.Joints) { if (j == null) continue; gap = Mathf.Max(gap, j.Gap); Vector3 r = Joint.Log(j.Between); for (int k = 0; k < 3; k++) wrong = Mathf.Max(wrong, Mathf.Max(j.Low[k] - r[k], r[k] - j.High[k])); } });
            TestContext.WriteLine($"apart {gap * 1000f:F0} mm, past its end {wrong * Mathf.Rad2Deg:F0} degrees, ends at {d.Centre}");
            Assert.That(gap, Is.LessThan(0.05f)); Assert.That(wrong, Is.LessThan(0.45f)); Assert.That(d.Centre.y, Is.LessThan(1.98f));
        }

        [Test]
        public void InTheAir_ItsMusclesCannotMoveItNorSpinIt()
        {
            var w = new World { Sleeping = false, Gravity = Vector3.zero }; var d = new Doll(w, new Vector3(0f, 5f, 0f)); var random = new System.Random(2); Vector3 start = Vector3.zero, spin = Vector3.zero;
            foreach (var b in d.Parts) b.Drag = 0f;
            Vector3 Centre() { Vector3 c = Vector3.zero; foreach (var b in d.Parts) c += b.Position * b.Mass; return c / d.Mass; }
            Vector3 Spin() { Vector3 c = Centre(), l = Vector3.zero; foreach (var b in d.Parts) l += b.AngularMomentum + Vector3.Cross(b.Position - c, b.Velocity) * b.Mass; return l; }
            start = Centre();
            for (int i = 0; i < 360; i++)
            {
                if (i % 40 == 0) foreach (var j in d.Joints) if (j != null) { j.Target = Joint.Exp(new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() * 0.4f - 0.2f, (float)random.NextDouble() * 0.4f - 0.2f)); j.Stiff = 80f; j.Damp = 8f; j.Most = 80f; }
                w.Step(Dt);
            }
            Assert.That((Centre() - start).magnitude, Is.LessThan(0.01f)); spin = Spin(); TestContext.WriteLine($"spin {spin.magnitude:F3} kg·m²/s"); Assert.That(spin.magnitude, Is.LessThan(0.6f));
        }

        [Test]
        public void TheSameFallIsTheSame()
        {
            Vector3 One() { var d = new Doll(Floor(), Vector3.zero); Run(d, 0.5f); d.Blow(Part.Chest, new Vector3(40f, 0f, 90f)); Run(d, 2f); return d[Part.Head].Position; }
            Assert.That(One(), Is.EqualTo(One()));
        }
    }
}
