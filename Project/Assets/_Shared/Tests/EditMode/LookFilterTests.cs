// Miguel Rodríguez Gallego
using NUnit.Framework;
using PhysicsSim.Shared;
using UnityEngine;

namespace PhysicsSim.Shared.Tests
{
    public class LookFilterTests
    {
        const float Frame = 1f / 60f;

        static LookFilter Ready(float dt = Frame)
        {
            var f = new LookFilter();
            for (int i = 0; i < 120; i++) f.Step(new Vector2(4f, 1f), dt, true);
            return f;
        }

        [Test]
        public void SteadyMovement_IsLeftAsItIs([Values(144f, 60f, 24f, 12f)] float rate)
        {
            var f = Ready(1f / rate);
            Assert.That(f.Step(new Vector2(12f, -7f), 1f / rate, true), Is.EqualTo(new Vector2(12f, -7f)));
        }

        [Test]
        public void ALongFrame_TurnsNoMoreThanAUsualOneCould()
        {
            var f = Ready();
            // 300 ms at the same speed of the hand: eighteen frames of movement in one
            var got = f.Step(new Vector2(4f, 1f) * 18f, 0.3f, true);
            Assert.That(got.x, Is.LessThanOrEqualTo(8.01f));
            Assert.That(got.x, Is.GreaterThan(4f));
            Assert.That(f.Step(new Vector2(4f, 1f), Frame, true), Is.EqualTo(new Vector2(4f, 1f)), "and the next one is normal");
        }

        [Test]
        public void AJumpFromNowhere_IsDropped_AndAQuickHandIsNot()
        {
            var f = Ready();
            Assert.That(f.Step(new Vector2(-640f, 0f), Frame, true), Is.EqualTo(Vector2.zero));
            Assert.That(f.Step(new Vector2(4f, 1f), Frame, true), Is.EqualTo(new Vector2(4f, 1f)));
            // a flick gathers speed over some frames: all of it arrives
            f = Ready();
            float sent = 0f, came = 0f;
            foreach (float x in new[] { 20f, 60f, 120f, 180f, 220f, 180f, 90f, 30f }) { sent += x; came += f.Step(new Vector2(x, 0f), Frame, true).x; }
            Assert.That(came, Is.EqualTo(sent).Within(1e-3f));
        }

        [Test]
        public void CapturingTheCursor_DoesNotMoveTheView()
        {
            var f = new LookFilter();
            for (int i = 0; i < 30; i++) f.Step(Vector2.zero, Frame, false);
            Assert.That(f.Step(new Vector2(500f, 200f), Frame, true), Is.EqualTo(Vector2.zero));
            Assert.That(f.Step(new Vector2(30f, 0f), Frame, true), Is.EqualTo(Vector2.zero));
            Assert.That(f.Step(new Vector2(5f, 0f), Frame, true), Is.EqualTo(new Vector2(5f, 0f)));
        }
    }
}
