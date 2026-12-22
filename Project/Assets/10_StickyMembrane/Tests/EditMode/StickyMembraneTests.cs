// Miguel Rodríguez Gallego
using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace PhysicsSim.StickyMembrane.Tests
{
    public class StickyMembraneTests
    {
        const float Dt = 1f / 60f;

        /// <summary> One press, hold and pull. Returns the greatest holding force and the work done against the glue </summary>
        static (float peak, float work, Membrane m) Peel(StickySettings s, float hold = 0.6f)
        {
            var m = new Membrane(s, new Vector3(0f, 0f, -1.2f));
            var script = new Script(Probe.PeelTest) { Hold = hold };
            float peak = 0f, work = 0f, last = 0f;
            for (int i = 0; i < 60 * 12 && script.Cycle == 0; i++)
            {
                m.Step(Dt, script.Next(m, Dt));
                if (!script.Pulling) continue;
                float f = m.Pull.z;
                peak = Mathf.Max(peak, f);
                work += Mathf.Max(0f, f) * (script.Pulled - last);
                last = script.Pulled;
            }
            Assert.IsTrue(m.Finite());
            return (peak, work, m);
        }

        [Test]
        public void TheSheetSettlesUnderItsOwnWeight()
        {
            var m = new Membrane(new StickySettings(), new Vector3(0f, 0f, -3f));
            for (int i = 0; i < 360; i++) m.Step(Dt, m.Ball);
            Assert.IsTrue(m.Finite());
            Assert.Less(m.Velocity.Max(v => v.magnitude), 2e-3f);
            // It sags in its own plane, but only a little
            Assert.Less(m.X.Max(x => Mathf.Abs(x.z)), 1e-4f);
            Assert.Less(m.Strain.Max(), 0.05f);
        }

        [Test]
        public void ItSticksAndLetsGo()
        {
            var (peak, work, m) = Peel(new StickySettings());
            int during = m.Broken.Count(b => b.time < 1.9f);
            TestContext.WriteLine($"{during} broke while pressing or holding");
            TestContext.WriteLine($"peak {peak:0.0} N, work {work:0.00} J, {m.Breaks} breaks");
            Assert.Greater(peak, 1f);
            Assert.Greater(m.Breaks, 20);
            Assert.AreEqual(0, m.Bonds);
        }

        [Test]
        public void ItPeelsFromTheRimInwards()
        {
            var (_, _, m) = Peel(new StickySettings());
            var r = m.Broken.Select(b => b.radius).ToArray();
            int part = Mathf.Max(1, r.Length / 5);
            float first = r.Take(part).Average(), last = r.Skip(r.Length - part).Average();
            TestContext.WriteLine($"{r.Length} breaks: the first fifth {first:0.000} m from the axis, the last {last:0.000} m");
            Assert.Greater(first, last * 1.3f);
        }

        /// <summary> First fifth of the breaks against the last fifth, as distance from the ball's axis </summary>
        static (float first, float last) Order(BreakRule rule)
        {
            var r = Peel(new StickySettings { Rule = rule }).m.Broken.Select(x => x.radius).ToArray();
            int part = Mathf.Max(1, r.Length / 5);
            return (r.Take(part).Average(), r.Skip(r.Length - part).Average());
        }

        [Test]
        public void TheStretchRuleLetsGoFromTheMiddle()
        {
            // A point that lets go at a fixed distance from home goes first where the sheet travelled furthest: the middle.
            // Force goes first where the sheet bends away from the ball: the rim
            var force = Order(BreakRule.Force);
            var stretch = Order(BreakRule.Stretch);
            TestContext.WriteLine($"by force: first {force.first:0.000} m, last {force.last:0.000} m; by stretch: first {stretch.first:0.000} m, last {stretch.last:0.000} m");
            Assert.Greater(force.first, force.last);
            Assert.Less(stretch.first, stretch.last);
        }

        [Test]
        public void GlueThatTouchesLongerHoldsMore()
        {
            // A slow glue, so that most of the curing happens while it is pressed rather than while it is pulled
            float quick = Peel(new StickySettings { Cure = 3f }, 0.02f).peak, slow = Peel(new StickySettings { Cure = 3f }, 2f).peak;
            TestContext.WriteLine($"peak after a tap {quick:0.0} N, after a long press {slow:0.0} N");
            Assert.Greater(slow, quick * 1.3f);
        }

        [Test]
        public void MoreSubstepsConverge()
        {
            // One XPBD pass per substep: the sheet is a little softer than asked until there are enough of them
            float a = Peel(new StickySettings { Substeps = 8 }).peak, b = Peel(new StickySettings { Substeps = 16 }).peak, c = Peel(new StickySettings { Substeps = 32 }).peak;
            TestContext.WriteLine($"peak with 8 substeps {a:0.0} N, 16 {b:0.0} N, 32 {c:0.0} N");
            Assert.Less(Mathf.Abs(c - b), Mathf.Abs(b - a));
        }

        [Test]
        public void ALetGoPointDoesNotStickAgainInTheSameTouch()
        {
            var m = new Membrane(new StickySettings { Tack = 1f }, new Vector3(0f, 0f, -1.2f));
            var script = new Script(Probe.PeelTest) { Hold = 0.5f };
            bool rebonded = false;
            var gone = new bool[m.X.Length];
            for (int i = 0; i < 60 * 4; i++)
            {
                m.Step(Dt, script.Next(m, Dt));
                for (int k = 0; k < gone.Length; k++)
                {
                    if (m.Spent[k]) gone[k] = true;
                    else if (gone[k] && !m.Spent[k]) gone[k] = false;
                    rebonded |= gone[k] && m.Bonded[k];
                }
            }
            Assert.Greater(m.Breaks, 0);
            Assert.IsFalse(rebonded);
        }

        [Test]
        public void TheSameRunTwiceIsTheSame()
        {
            var a = Peel(new StickySettings()).m;
            var b = Peel(new StickySettings()).m;
            Assert.AreEqual(a.Breaks, b.Breaks);
            Assert.AreEqual(a.X[a.X.Length / 2], b.X[b.X.Length / 2]);
        }
    }
}
