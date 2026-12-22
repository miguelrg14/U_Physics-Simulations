// Miguel Rodríguez Gallego
using System;
using NUnit.Framework;
using UnityEngine;

namespace PhysicsSim.Vehicle.Tests
{
    public class VehicleTests
    {
        const float Dt = 1f / 60f;

        static Car Still(Plain ground, Car car = null)
        {
            car ??= new Car();
            car.Place(Vector3.zero, 0f, 0f);
            for (int i = 0; i < 180; i++) car.Advance(Dt, ground);
            return car;
        }

        [Test]
        public void TheTyre_GivesTheMostAtSomeSlip_AndLessBeyond()
        {
            Assert.That(Tyre.Peak, Is.InRange(0.08f, 0.2f));
            Assert.That(Tyre.Curve(Tyre.Peak), Is.EqualTo(1f).Within(0.001f));
            Assert.That(Tyre.Curve(1f), Is.InRange(0.6f, 0.9f), "sliding whole");
            // Across and along share the same grip
            var random = new System.Random(3);
            for (int i = 0; i < 1000; i++)
            {
                var slip = new Vector2((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f);
                float load = 500f + 6000f * (float)random.NextDouble();
                Vector2 f = Tyre.Force(slip, 1f, load);
                Assert.That(f.magnitude, Is.LessThanOrEqualTo(Tyre.Grip(1f, load) * load * 1.0001f));
                Assert.That(Vector2.Angle(f, slip), Is.LessThan(0.1f));
            }
        }

        [Test]
        public void AtRest_TheWheelsCarryTheWeight_AndItHoldsOnASlope()
        {
            var car = Still(new Plain());
            float sum = 0f;
            foreach (var w in car.Wheels) sum += w.Load;
            Assert.That(sum, Is.EqualTo(car.Mass * Car.Gravity).Within(5f));
            Assert.That(car.Position.y, Is.EqualTo(car.CentreHeight).Within(0.002f));

            var slope = new Plain { Shape = (x, z) => z * 0.2f };
            car = new Car(); car.Place(Vector3.zero, 0f, 0f); car.Brake = 1f;
            for (int i = 0; i < 120; i++) car.Advance(Dt, slope);
            Vector3 before = car.Position;
            for (int i = 0; i < 600; i++) car.Advance(Dt, slope);
            Assert.That((car.Position - before).magnitude, Is.LessThan(0.01f), "ten seconds with the brakes on a 20 % slope");
        }

        [Test]
        public void ItBouncesAtTheFrequencyAskedFor([Values(1.2f, 1.8f, 3f)] float hz)
        {
            var ground = new Plain();
            var car = new Car { SpringHz = hz, Damping = 0.02f };
            car.Place(Vector3.zero, 0f, 0f);
            car.Position += Vector3.up * 0.02f;
            float last = 1f, first = -1f, end = 0f;
            int waves = -1;
            for (int i = 1; waves < 6 && i < 5000; i++)
            {
                car.Advance(1f / 240f, ground);
                float y = car.Position.y - car.CentreHeight;
                if (last < 0f && y >= 0f) { end = i / 240f; if (waves++ < 0) first = end; }
                last = y;
            }
            Assert.That(6f / (end - first), Is.EqualTo(hz).Within(hz * 0.02f));
        }

        [Test]
        public void Braking_MovesTheWeightThatStaticsSay()
        {
            var ground = new Plain();
            var car = new Car();
            car.Place(Vector3.zero, 0f, 30f);
            for (int i = 0; i < 70; i++) { car.Brake = 0.45f; car.Advance(Dt, ground); }
            float moved = (car.Wheels[0].Load + car.Wheels[1].Load - car.Wheels[2].Load - car.Wheels[3].Load) * 0.5f;
            float theory = car.Mass * -car.Acceleration.z * car.CentreHeight / car.WheelBase;
            Assert.That(theory, Is.GreaterThan(1000f));
            Assert.That(moved, Is.EqualTo(theory).Within(theory * 0.07f));
            Assert.That(car.Forward.y, Is.LessThan(-0.005f), "the nose goes down");
        }

        static float Stop(bool abs, float friction)
        {
            var ground = new Plain { Friction = (x, z) => friction };
            var car = new Car { Abs = abs };
            car.Place(Vector3.zero, 0f, 27.8f);
            for (int i = 0; i < 2400 && car.Speed > 0.2f; i++) { car.Brake = 1f; car.Advance(Dt, ground); }
            return car.Position.z;
        }

        [Test]
        public void TheAbs_StopsNearTheBestThereIs_AndSoonerThanLockedWheels([Values(1.05f, 0.5f)] float friction)
        {
            float with = Stop(true, friction), without = Stop(false, friction), best = 27.8f * 27.8f / (2f * friction * Car.Gravity);
            Assert.That(with, Is.LessThan(best * 1.1f));
            Assert.That(with, Is.LessThan(without * 0.88f));
        }

        [Test]
        public void WithTheAbs_ItStillSteersWhileBraking()
        {
            float Side(bool abs)
            {
                var ground = new Plain();
                var car = new Car { Abs = abs };
                car.Place(Vector3.zero, 0f, 25f);
                for (int i = 0; i < 90; i++) { car.Brake = 1f; car.Steer = i > 12 ? 0.25f : 0f; car.Advance(Dt, ground); }
                return car.Position.x;
            }
            Assert.That(Side(true), Is.GreaterThan(2f));
            Assert.That(Side(true), Is.GreaterThan(Side(false) * 2.5f));
        }

        [Test]
        public void TheWeight_DecidesWhetherItRunsWideOrSpins()
        {
            (float radius, bool spun) Turn(float front)
            {
                var ground = new Plain();
                var car = new Car { FrontWeight = front, FrontRoll = front, Drive = Drive.Rear };
                car.Build();
                car.Place(Vector3.zero, 0f, 6f);
                float steer = Mathf.Atan(car.WheelBase / 30f) / Car.MostSteer;
                for (int i = 0; i < 60 * 40; i++)
                {
                    car.Steer = steer;
                    car.Throttle = Mathf.Clamp01(0.12f + 6f + i * Dt * 0.45f - car.Speed);
                    car.Advance(Dt, ground);
                    if (Mathf.Abs(Vector3.Dot(car.Velocity, car.Rotation * Vector3.right)) > 0.6f * Mathf.Abs(car.Speed)) return (0f, true);
                }
                return (car.Speed / car.Turning.y, false);
            }
            var heavyNose = Turn(0.6f);
            Assert.That(heavyNose.spun, Is.False);
            Assert.That(heavyNose.radius, Is.GreaterThan(45f), "asked for 30 m");
            Assert.That(Turn(0.4f).spun, Is.True);
        }

        [Test]
        public void TheBestLine_StaysOnTheRoad_AndIsFasterThanTheMiddle()
        {
            Circuit road = new Circuit(), middle = new Circuit(false);
            float a = 0f, b = 0f;
            for (int i = 0; i < road.Count; i++)
            {
                Assert.That(Mathf.Abs(road.Offset[i]), Is.LessThan(Circuit.HalfWidth - 0.8f), "with room for half a car");
                a += road.Spacing / road.Pace[i]; b += middle.Spacing / middle.Pace[i];
            }
            Assert.That(a, Is.LessThan(b));
        }

        [Test]
        public void ThePilot_GoesRoundOnTheRoad([Values] Drive drive, [Values(1.05f, 0.6f)] float grip)
        {
            var road = new Circuit(true, grip);
            var car = new Car { Drive = drive };
            var driver = new Driver();
            driver.Start(road, car, 0);
            float t = 0f, far = 0f;
            for (; driver.Laps < 2 && t < 300f; t += Dt)
            {
                driver.Take(car, road, Dt);
                car.Advance(Dt, road);
                far = Mathf.Max(far, Mathf.Abs(road.Across(car.Position.x, car.Position.z, out _)));
            }
            float ideal = 0f;
            for (int i = 0; i < road.Count; i++) ideal += road.Spacing / road.Pace[i];
            Assert.That(driver.Laps, Is.EqualTo(2));
            Assert.That(far, Is.LessThan(Circuit.HalfWidth + 0.3f));
            Assert.That(driver.LastLap, Is.LessThan(ideal * 1.12f));
        }

        [Test]
        public void TheSameLap_IsTheSame()
        {
            double Lap()
            {
                var road = new Circuit(); var car = new Car(); var driver = new Driver();
                driver.Start(road, car, 0);
                for (int i = 0; i < 1500; i++) { driver.Take(car, road, Dt); car.Advance(Dt, road); }
                return car.Position.x + car.Position.z * 1000.0;
            }
            Assert.That(Lap(), Is.EqualTo(Lap()));
        }
    }
}
