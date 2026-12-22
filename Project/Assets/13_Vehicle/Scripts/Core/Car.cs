// Miguel Rodríguez Gallego
using System;
using UnityEngine;

namespace PhysicsSim.Vehicle
{
    /// <summary> The ground under the wheels </summary>
    public interface IGround
    {
        /// <summary> Height at a place, how much it grips there, and which way is up </summary>
        float Height(float x, float z, out Vector3 normal, out float friction);
    }

    public enum Drive { Front, Rear, All }
    public enum Differential { Open, Limited, Locked }

    public sealed class Wheel
    {
        public Vector3 Mount; // from the centre of mass, where the spring starts
        public bool Front, Left;
        public float Spin, Angle, Turn; // rad/s, rad, steering
        public float Squeeze, SqueezeSpeed, Load; // metres, m/s, newtons
        public Vector2 Slip, Force; // along and across
        public float Release = 1f; // what the ABS lets through
        public bool Grounded;
        public Vector3 Contact, Normal, Forward, Side;
        public float Friction;
        /// <summary> Metres per second that the rubber slides over the ground </summary>
        public float Sliding;
    }

    /// <summary>
    ///     A body on four springs, four wheels that spin on their own, and an engine. Nobody writes that it dives when it
    ///     brakes, understeers or spins: it comes out of the forces at the four contacts.
    /// </summary>
    public sealed class Car
    {
        public const float Radius = 0.33f, Gravity = 9.81f, Step = 1f / 960f;
        const float WheelInertia = 1.3f, EngineInertia = 0.14f, Travel = 0.24f;
        static readonly float[] Gears = { 3.3f, 2.1f, 1.52f, 1.17f, 0.95f, 0.79f };
        const float Final = 3.6f, Idle = 900f, Limit = 7000f;

        // Settings
        public float Mass = 1260f, WheelBase = 2.55f, Width = 1.56f, CentreHeight = 0.5f;
        /// <summary> Share of the weight on the front wheels </summary>
        public float FrontWeight = 0.5f;
        public float SpringHz = 1.8f, Damping = 0.45f, RollBar = 14000f, FrontRoll = 0.55f;
        public Drive Drive = Drive.Rear;
        public Differential Differential = Differential.Limited;
        public bool Abs = true, TractionControl = true;
        public float Power = 1f, BrakeTorque = 3400f, BrakeFront = 0.64f, Wing = 0.9f, DragArea = 0.68f;
        public const float MostSteer = 0.6f;

        // Controls: -1..1 steering (right is positive), 0..1 the rest
        public float Steer, Throttle, Brake, HandBrake;
        public bool Reverse;

        // State
        public Vector3 Position, Velocity, Turning; // turning: in the axes of the body
        public Quaternion Rotation = Quaternion.identity;
        public readonly Wheel[] Wheels = new Wheel[4];
        public int Gear;
        public float Rpm = Idle, ShiftClock;
        public Vector3 Acceleration; // in the axes of the body, smoothed a little
        public double Travelled;
        Vector3 inertia;
        float throttleCut = 1f;

        public Car() { Build(); }

        /// <summary> Puts the wheels where the settings say. Call it after changing the size or the weight </summary>
        public void Build()
        {
            float front = WheelBase * (1f - FrontWeight), rear = WheelBase * FrontWeight;
            for (int i = 0; i < 4; i++)
            {
                bool f = i < 2, left = i % 2 == 0;
                Wheels[i] ??= new Wheel();
                Wheels[i].Front = f; Wheels[i].Left = left;
                Wheels[i].Mount = new Vector3(left ? -Width * 0.5f : Width * 0.5f, 0f, f ? front : -rear);
            }
            inertia = new Vector3(1.35f, 1.5f, 0.42f) * Mass; // pitch, yaw, roll
        }

        static Quaternion Back(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);

        public Vector3 Up => Rotation * Vector3.up;
        public Vector3 Forward => Rotation * Vector3.forward;
        public float Speed => Vector3.Dot(Velocity, Forward);

        float Share(Wheel w) => (w.Front ? FrontWeight : 1f - FrontWeight) * 0.5f;
        /// <summary> Newtons per metre: chosen so that each end bounces at the frequency asked for </summary>
        public float Spring(Wheel w) { float o = 2f * Mathf.PI * SpringHz; return o * o * Mass * Share(w); }
        float Damper(Wheel w) => 2f * Damping * Mathf.Sqrt(Spring(w) * Mass * Share(w));
        /// <summary> How far each spring is squeezed by the weight alone </summary>
        public float Rest => Gravity / Mathf.Pow(2f * Mathf.PI * SpringHz, 2f);
        /// <summary> From the mount down to the ground when nothing pushes the spring </summary>
        float Free => CentreHeight + Rest;

        public void Place(Vector3 at, float yaw, float speed)
        {
            Rotation = new Quaternion(0f, Mathf.Sin(yaw * 0.5f), 0f, Mathf.Cos(yaw * 0.5f));
            Position = at + Vector3.up * CentreHeight;
            Velocity = Forward * speed;
            Turning = Acceleration = Vector3.zero;
            Travelled = 0;
            foreach (var w in Wheels) { w.Spin = speed / Radius; w.Slip = Vector2.zero; w.Squeeze = Rest; w.Release = 1f; }
            throttleCut = 1f; ShiftClock = 0f; Reverse = false;
            Gear = 0;
            while (Gear < Gears.Length - 1 && RpmAt(speed, Gear) > 5200f) Gear++;
        }

        static float RpmAt(float speed, int gear) => Mathf.Abs(speed) / Radius * Gears[gear] * Final * 30f / Mathf.PI;

        /// <summary> Newton metres at full throttle </summary>
        public static float Torque(float rpm) => rpm > Limit ? 0f : 330f * Mathf.Clamp01(0.55f + 0.45f * Mathf.Sin(Mathf.Clamp01((rpm - 700f) / 4400f) * Mathf.PI * 0.5f) - 0.28f * Mathf.Pow(Mathf.Max(0f, rpm - 5100f) / 1900f, 2f));

        public void Advance(float dt, IGround ground)
        {
            int steps = Mathf.Max(1, Mathf.RoundToInt(dt / Step));
            for (int i = 0; i < steps; i++) Substep(dt / steps, ground);
        }

        void Substep(float dt, IGround ground)
        {
            Vector3 up = Up, force = Vector3.down * (Gravity * Mass), torque = Vector3.zero, before = Velocity;
            Vector3 spin = Rotation * Turning; // in the world
            float speed = Speed;

            // ── Springs
            foreach (var w in Wheels)
            {
                Vector3 mount = Position + Rotation * w.Mount;
                float ground_ = ground.Height(mount.x, mount.z, out Vector3 normal, out float friction);
                float lean = Mathf.Max(0.3f, Vector3.Dot(up, normal));
                float length = (mount.y - ground_) * normal.y / lean;
                w.Normal = normal; w.Friction = friction;
                w.Contact = mount - up * length;
                w.Grounded = length < Free;
                w.Squeeze = Mathf.Clamp(Free - length, 0f, Travel + 0.1f);
                Vector3 there = Velocity + Vector3.Cross(spin, w.Contact - Position);
                w.SqueezeSpeed = w.Grounded ? -Vector3.Dot(there, normal) / lean : 0f;
            }
            for (int i = 0; i < 4; i++)
            {
                var w = Wheels[i];
                if (!w.Grounded) { w.Load = 0f; continue; }
                float push = Spring(w) * w.Squeeze + Damper(w) * w.SqueezeSpeed;
                push += RollBar * 2f * (w.Front ? FrontRoll : 1f - FrontRoll) * (w.Squeeze - Wheels[i ^ 1].Squeeze);
                if (w.Squeeze > Travel) push += 250000f * (w.Squeeze - Travel); // the rubber stop
                w.Load = Mathf.Max(0f, push);
            }

            // ── Engine, gearbox and brakes, as torque on each wheel
            Span<float> drive = stackalloc float[4], inertias = stackalloc float[4];
            Engine(dt, speed, drive, inertias);

            float steer = Steer * MostSteer;
            for (int i = 0; i < 4; i++)
            {
                var w = Wheels[i];
                w.Turn = 0f;
                if (w.Front && Mathf.Abs(steer) > 1e-4f)
                {
                    // Ackermann: both front wheels turn about the same point
                    float radius = WheelBase / Mathf.Tan(steer);
                    w.Turn = Mathf.Atan(WheelBase / (radius - w.Mount.x));
                }
                Vector3 way = Rotation * new Vector3(Mathf.Sin(w.Turn), 0f, Mathf.Cos(w.Turn));
                w.Forward = (way - w.Normal * Vector3.Dot(way, w.Normal)).normalized;
                w.Side = Vector3.Cross(w.Normal, w.Forward);
                float rolling = 0f, along = 0f;
                if (w.Load > 0f)
                {
                    Vector3 there = Velocity + Vector3.Cross(spin, w.Contact - Position);
                    along = Vector3.Dot(there, w.Forward);
                    float across = Vector3.Dot(there, w.Side), rolls = Mathf.Abs(along);
                    var slide = new Vector2(w.Spin * Radius - along, -across);
                    w.Sliding = slide.magnitude;
                    // The slip follows what the wheel does with some delay, by distance and not by time. When the car
                    // is still this same thing is a spring, and holds it on a slope
                    w.Slip = (w.Slip + slide * (dt / Tyre.Relaxation)) / (1f + rolls * dt / Tyre.Relaxation);
                    w.Slip = Vector2.ClampMagnitude(w.Slip, 1.5f);
                    Vector2 felt = w.Slip + slide * (0.02f * Mathf.Clamp01(1f - rolls / 4f));
                    w.Force = Tyre.Force(felt, w.Friction, w.Load);
                    Vector3 f = w.Normal * w.Load + w.Forward * w.Force.x + w.Side * w.Force.y;
                    force += f;
                    torque += Vector3.Cross(w.Contact - Position, f);
                    rolling = 0.012f * w.Load * Radius;
                }
                else { w.Force = w.Slip = Vector2.zero; w.Sliding = 0f; }

                // ── The wheel spins with what is left between the engine and the ground
                w.Spin += dt * (drive[i] - w.Force.x * Radius) / inertias[i];
                float brake = Brake * BrakeTorque * (w.Front ? BrakeFront : 1f - BrakeFront);
                if (Abs && Brake > 0f && along > 1.5f)
                {
                    // Looks at the speed of the wheel, which tells before the force does
                    float locks = 1f - w.Spin * Radius / along;
                    w.Release = Mathf.Clamp(w.Release + dt * Mathf.Clamp((Tyre.Peak - locks) * 120f, -25f, 8f), 0.02f, 1f);
                }
                else w.Release = 1f;
                brake = brake * w.Release + (w.Front ? 0f : HandBrake * 2600f) + rolling;
                w.Spin = Mathf.MoveTowards(w.Spin, 0f, dt * brake / inertias[i]);
                w.Angle = Mathf.Repeat(w.Angle + w.Spin * dt, Mathf.PI * 2f);
            }

            // ── Air: slows down and pushes to the ground
            float fast = Velocity.magnitude, air = 0.5f * 1.2f * fast;
            force -= Velocity * (air * DragArea);
            force -= up * (air * fast * Wing);

            Velocity += force * (dt / Mass);
            Vector3 t = Back(Rotation) * torque, l = Vector3.Scale(inertia, Turning);
            Vector3 change = t - Vector3.Cross(Turning, l);
            Turning += new Vector3(change.x / inertia.x, change.y / inertia.y, change.z / inertia.z) * dt;
            Position += Velocity * dt;
            Vector3 s = Turning * (0.5f * dt);
            var d = Rotation * new Quaternion(s.x, s.y, s.z, 0f);
            Rotation = new Quaternion(Rotation.x + d.x, Rotation.y + d.y, Rotation.z + d.z, Rotation.w + d.w).normalized;
            Travelled += fast * dt;
            Acceleration = Vector3.Lerp(Acceleration, Back(Rotation) * ((Velocity - before) / dt), dt * 18f);
        }

        void Engine(float dt, float speed, Span<float> drive, Span<float> inertias)
        {
            float spin = 0f, slip = 0f;
            int driven = 0;
            for (int i = 0; i < 4; i++)
            {
                inertias[i] = WheelInertia;
                if (!Driven(Wheels[i])) continue;
                driven++;
                spin += Wheels[i].Spin;
                if (Wheels[i].Slip.x > 0f) slip = Mathf.Max(slip, Wheels[i].Slip.magnitude); // what it slips across counts too
            }
            spin /= driven;
            float ratio = (Reverse ? -Gears[0] : Gears[Gear]) * Final;
            Rpm = Mathf.Lerp(Rpm, Mathf.Max(Idle, Mathf.Abs(spin * ratio) * 30f / Mathf.PI), dt * 40f);
            ShiftClock = Mathf.Max(0f, ShiftClock - dt);
            if (ShiftClock <= 0f && !Reverse)
            {
                int to = Gear;
                float real = RpmAt(speed, Gear); // by the road, so that a wheel that spins does not change gear
                if (real > 6500f && Gear < Gears.Length - 1) to++;
                else if (Gear > 0 && RpmAt(speed, Gear - 1) < 5000f) to--;
                if (to != Gear) { Gear = to; ShiftClock = 0.16f; }
            }
            if (TractionControl) throttleCut = Mathf.Clamp(throttleCut + dt * (slip > Tyre.Peak * 1.1f ? -12f : 5f), 0.05f, 1f);
            else throttleCut = 1f;
            float engine = Torque(Rpm) * Power * Throttle * throttleCut - 45f * (1f - Throttle) * Mathf.Clamp01((Rpm - Idle) / 2500f) * Mathf.Sign(spin * ratio);
            if (ShiftClock > 0f) engine = 0f;
            float each = engine * ratio * 0.9f / driven, turned = EngineInertia * ratio * ratio / driven;
            for (int i = 0; i < 4; i++) if (Driven(Wheels[i])) { drive[i] = each; inertias[i] += turned; }
            for (int axle = 0; axle < 4; axle += 2)
            {
                if (!Driven(Wheels[axle]) || Differential == Differential.Open) continue;
                // Takes from the fast one and gives to the slow one, as much as its clutches hold
                float most = Differential == Differential.Locked ? 1e9f : 60f + 0.45f * Mathf.Abs(each) * 2f;
                float pass = Mathf.Clamp((Wheels[axle].Spin - Wheels[axle + 1].Spin) * inertias[axle] / dt * 0.25f, -most, most);
                drive[axle] -= pass; drive[axle + 1] += pass;
            }
        }

        public bool Driven(Wheel w) => Drive == Drive.All || (Drive == Drive.Front) == w.Front;
    }
}
