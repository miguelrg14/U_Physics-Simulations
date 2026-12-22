// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;
using PhysicsSim.Collision3D;

namespace PhysicsSim.Ragdoll
{
    public enum Part { Pelvis, Chest, Head, ArmL, HandL, ArmR, HandR, ThighL, ShinL, FootL, ThighR, ShinR, FootR }
    public enum Mood { Standing, Stepping, Falling, Lying, Lifted }

    /// <summary>
    ///     A body of thirteen pieces that keeps its feet with nothing but the torque of its joints. It looks at one point, where
    ///     its weight would come to rest if it did nothing (Pratt, "Capture Point", 2006). While that point is over the feet, it
    ///     moves the pressure under them; when it leaves, it puts a foot there; when no foot gets there, it falls and covers itself
    /// </summary>
    public sealed class Doll
    {
        public readonly World World;
        public readonly Body[] Parts = new Body[13];
        /// <summary> The joint above each part. The pelvis has none </summary>
        public readonly Joint[] Joints = new Joint[13];
        public float Mass { get; private set; }

        // What it is asked for
        public Vector3 Wish;            // speed it should walk at, m/s
        public float Heading;           // where to look, radians
        public bool Limp, Covers = true, Steps = true, Crane = true;

        // What it knows
        public Mood Mood { get; private set; }
        public Vector3 Centre { get; private set; }
        public Vector3 Speed { get; private set; }
        public Vector3 Capture { get; private set; }
        public Vector3 Pressure { get; private set; }
        public Vector3 Foothold { get; private set; }
        public int Swing { get; private set; } = -1;
        public int Taken { get; private set; }
        public float Clock { get; private set; }
        public float Ground;
        public Vector3 Hook { get; private set; }
        public bool Hooked => Mood == Mood.Lifted;
        /// <summary> The fastest the head has hit anything since it last stood </summary>
        public float HeadHit { get; private set; }
        readonly bool[] down = new bool[2];
        readonly float[] load = new float[2];
        Vector3 liftOff, away; float phase, calm; int tidy = -1;
        float trim; Vector3 landedAt; float landedWhen;

        public const float Thigh = 0.42f, Shin = 0.42f, Ankle = 0.08f, HipSide = 0.095f, Width = 0.21f;
        const float Tall = 0.985f; // share of the straight leg it stands on
        public float StepTime = 0.36f, Hurry = 0.26f;
        float lasts = 0.36f;

        public Body this[Part p] => Parts[(int)p];
        Joint J(Part p) => Joints[(int)p];
        static Part Leg(int side, int k) => (Part)((side == 0 ? 7 : 10) + k);

        public Doll(World world, Vector3 at, float heading = 0f)
        {
            World = world; Heading = heading; Ground = at.y;
            void Make(Part p, Shape s, Vector3 centre, float mass, float least)
            {
                var b = world.Add(s, centre, Quaternion.identity, mass / s.Volume);
                // Small pieces between big ones are hard to hold: they turn as if they were a little wider
                var i = b.InvInertia; b.InvInertia = new Vector3(Mathf.Min(i.x, 1f / least), Mathf.Min(i.y, 1f / least), Mathf.Min(i.z, 1f / least));
                b.Friction = p == Part.FootL || p == Part.FootR ? 1f : 0.5f; b.Look = (int)p; Parts[(int)p] = b; Mass += mass;
            }
            Make(Part.Pelvis, Shape.Box(new Vector3(0.27f, 0.17f, 0.17f)), new Vector3(0f, 0.985f, 0f), 11f, 0.08f);
            Make(Part.Chest, Shape.Box(new Vector3(0.32f, 0.36f, 0.19f)), new Vector3(0f, 1.27f, 0f), 24f, 0.2f);
            Make(Part.Head, Shape.Capsule(0.03f, 0.1f), new Vector3(0f, 1.63f, 0.01f), 5f, 0.03f);
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? -1f : 1f; int arm = s == 0 ? 3 : 5, leg = s == 0 ? 7 : 10;
                Make((Part)arm, Shape.Capsule(0.1f, 0.045f), new Vector3(x * 0.225f, 1.29f, 0f), 2.2f, 0.02f);
                Make((Part)(arm + 1), Shape.Capsule(0.125f, 0.04f), new Vector3(x * 0.225f, 0.995f, 0f), 1.8f, 0.02f);
                Make((Part)leg, Shape.Capsule(0.14f, 0.07f), new Vector3(x * HipSide, 0.71f, 0f), 8f, 0.1f);
                Make((Part)(leg + 1), Shape.Capsule(0.15f, 0.05f), new Vector3(x * HipSide, 0.29f, 0f), 3.7f, 0.06f);
                Make((Part)(leg + 2), Shape.Box(new Vector3(0.1f, 0.075f, 0.25f)), new Vector3(x * HipSide, 0.0375f, 0.045f), 1.3f, 0.015f);
            }
            void Tie(Part a, Part b, Vector3 anchor, Vector3 low, Vector3 high) { var j = new Joint(this[a], this[b], anchor, low, high); Joints[(int)b] = j; world.Joints.Add(j); world.KeepApart(this[a], this[b]); }
            Tie(Part.Pelvis, Part.Chest, new Vector3(0f, 1.08f, 0f), new Vector3(-0.4f, -0.5f, -0.4f), new Vector3(0.9f, 0.5f, 0.4f));
            Tie(Part.Chest, Part.Head, new Vector3(0f, 1.48f, 0f), new Vector3(-0.6f, -1.1f, -0.5f), new Vector3(0.7f, 1.1f, 0.5f));
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? -1f : 1f; int arm = s == 0 ? 3 : 5;
                // The arm goes forwards and outwards, and little the other way
                Tie(Part.Chest, (Part)arm, new Vector3(x * 0.225f, 1.42f, 0f), new Vector3(-2.7f, -0.9f, s == 0 ? -2f : -0.15f), new Vector3(0.9f, 0.9f, s == 0 ? 0.15f : 2f));
                Tie((Part)arm, (Part)(arm + 1), new Vector3(x * 0.225f, 1.15f, 0f), new Vector3(-2.4f, 0f, 0f), new Vector3(0f, 0f, 0f));
                Tie(Part.Pelvis, Leg(s, 0), new Vector3(x * HipSide, 0.92f, 0f), new Vector3(-2f, -0.6f, s == 0 ? -0.9f : -0.45f), new Vector3(0.6f, 0.6f, s == 0 ? 0.45f : 0.9f));
                Tie(Leg(s, 0), Leg(s, 1), new Vector3(x * HipSide, 0.5f, 0f), Vector3.zero, new Vector3(2.4f, 0f, 0f));
                Tie(Leg(s, 1), Leg(s, 2), new Vector3(x * HipSide, Ankle, 0f), new Vector3(-0.7f, -0.3f, -0.45f), new Vector3(0.8f, 0.3f, 0.45f));
                world.KeepApart(this[Part.Pelvis], this[(Part)(arm + 1)]); world.KeepApart(this[Part.Pelvis], this[(Part)arm]); world.KeepApart(this[Leg(s, 0)], this[(Part)(arm + 1)]);
                world.KeepApart(this[Part.Chest], this[Leg(s, 0)]);
            }
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) world.KeepApart(this[Leg(0, i)], this[Leg(1, j)]);
            var turn = Turn.About(Vector3.up, heading);
            foreach (var b in Parts) { b.Position = at + turn * b.Position; b.Rotation = turn; b.Place(); b.Drag = 0.3f; }
            Look();
        }

        // ───────────────────────────── What it feels ─────────────────────────────

        void Look()
        {
            Vector3 c = Vector3.zero, v = Vector3.zero;
            foreach (var b in Parts) { c += b.Position * b.Mass; v += b.Velocity * b.Mass; }
            Centre = c / Mass; Speed = v / Mass;
            down[0] = down[1] = false; load[0] = load[1] = 0f;
            foreach (var k in World.Contacts)
                for (int s = 0; s < 2; s++)
                {
                    var foot = this[Leg(s, 2)];
                    if (k.A != foot && k.B != foot || Array.IndexOf(Parts, k.A) >= 0 && Array.IndexOf(Parts, k.B) >= 0) continue;
                    for (int i = 0; i < k.Count; i++) if (k.Points[i].Push > 0f) { down[s] = true; load[s] += k.Points[i].Push; }
                }
        }

        public bool Down(int side) => down[side];
        Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        Vector3 Sole(int side) { var f = this[Leg(side, 2)]; return f.Position - f.Rotation * new Vector3(0f, 0.0375f, 0f); }
        Vector3 AnkleAt(int side) => J(Leg(side, 2)).Anchor;
        public Vector3 GroundSpeed;
        /// <summary> Which way it feels down is, a little late: in a wagon that brakes it is not straight below </summary>
        Vector3 feels;

        // ───────────────────────────── What it does ─────────────────────────────

        /// <summary> Call before each step of the world </summary>
        public void Think(float dt)
        {
            Look();
            Clock += dt;
            foreach (var j in Joints) if (j != null) { j.Torque = Vector3.zero; }
            feels = Vector3.Lerp(feels, World.Gravity, 1f - Mathf.Exp(-dt / 0.15f));
            Vector3 moving = Flat(Speed - GroundSpeed);
            float high = Mathf.Max(0.4f, Centre.y - Ground), omega = Mathf.Sqrt(9.81f / high);
            Capture = new Vector3(Centre.x, Ground, Centre.z) + moving / omega + Flat(feels) / (omega * omega);
            float hit = HeadSpeed(); if (Mood == Mood.Falling || Mood == Mood.Lying) HeadHit = Mathf.Max(HeadHit, hit);
            if (Limp) { Relax(0f, 1.5f); Mood = Mood.Falling; Swing = -1; calm = 0f; return; }

            Vector3 up = this[Part.Pelvis].Rotation * Vector3.up, chest = this[Part.Chest].Rotation * Vector3.up;
            if (Mood == Mood.Standing || Mood == Mood.Stepping)
            {
                bool lost = up.y < 0.55f || chest.y < 0.45f || this[Part.Pelvis].Position.y - Ground < 0.6f || (Capture - Centre).magnitude > 3f;
                if (lost) { Mood = Mood.Falling; away = moving.sqrMagnitude > 0.01f ? moving.normalized : Flat(chest).normalized; calm = 0f; Swing = -1; HeadHit = 0f; }
            }
            switch (Mood)
            {
                case Mood.Falling: case Mood.Lying: Fall(dt); break;
                case Mood.Lifted: Rise(dt); break;
                default: Balance(dt, omega); break;
            }
        }

        float HeadSpeed()
        {
            float most = 0f; var head = this[Part.Head];
            foreach (var k in World.Contacts)
                if ((k.A == head || k.B == head) && (Array.IndexOf(Parts, k.A) < 0 || Array.IndexOf(Parts, k.B) < 0))
                    for (int i = 0; i < k.Count; i++) if (k.Points[i].MostPush > 0f) most = Mathf.Max(most, -k.Points[i].Approach);
            return most;
        }

        void Hold(Part p, Vector3 bend, float stiff, float damp, float most) => Hold(p, Joint.Exp(bend), stiff, damp, most);
        void Hold(Part p, Quaternion pose, float stiff, float damp, float most) { var j = J(p); j.Target = pose; j.Stiff = stiff; j.Damp = damp; j.Most = most; }
        void Relax(float stiff, float damp) { foreach (var j in Joints) if (j != null) { j.Target = Quaternion.identity; j.Stiff = stiff; j.Damp = damp; j.Most = 60f; } }

        void Balance(float dt, float omega)
        {
            var heading = Turn.About(Vector3.up, Heading);
            Vector3 right = heading * Vector3.right, ahead = heading * Vector3.forward;
            bool walking = Wish.sqrMagnitude > 0.0025f;

            // ── Where the pressure should be, and the force that goes with it ──
            Vector3 a = Flat(Sole(0)), b = Flat(Sole(1)), xi = Flat(Capture), rest = (a + b) / 2f;
            float[] share = new float[2]; var under = new Vector3[2];
            // To gather its feet it first leans on the one it is not going to lift
            if (Mood == Mood.Standing && tidy >= 0) { Vector3 o = tidy == 0 ? b : a, other = tidy == 0 ? a : b; rest = o + (other - o).normalized * Mathf.Min(0.05f, (other - o).magnitude / 2f); }
            Vector3 want = xi + (xi - rest) * 1.5f, p;
            if (Mood == Mood.Stepping) { int s = 1 - Swing; share[s] = 1f; under[s] = Inside(s, StanceAim(s, xi, omega, walking, right, ahead)); p = under[s]; }
            else
            {
                Vector3 line = b - a; float t = Mathf.Clamp01(Vector3.Dot(want - a, line) / Mathf.Max(1e-4f, line.sqrMagnitude));
                if (!down[0] && down[1]) t = 1f; else if (!down[1] && down[0]) t = 0f;
                Vector3 off = want - (a + line * t);
                under[0] = Inside(0, a + off); under[1] = Inside(1, b + off); share[0] = 1f - t; share[1] = t;
                p = under[0] * share[0] + under[1] * share[1];
            }
            Pressure = new Vector3(p.x, Ground, p.z);

            // No higher than the legs reach with the feet where they are
            float legs = Ankle + (Thigh + Shin) * Tall;
            for (int s = 0; s < 2; s++)
            {
                if (share[s] < 0.15f) continue;
                Vector3 leg = Flat(J(Leg(s, 0)).Anchor - AnkleAt(s)); float whole = (Thigh + Shin) * 0.99f;
                legs = Mathf.Min(legs, Ankle + Mathf.Sqrt(Mathf.Max(0.3f, whole * whole - leg.sqrMagnitude)));
            }
            float height = this[Part.Pelvis].Position.y + 0f - Ground - 0.065f;
            float lift = Mass * Mathf.Clamp(9.81f + 160f * (legs - height) - 22f * Speed.y, 2f, 22f);
            Vector3 force = Flat(Centre - p) * (Mass * omega * omega);
            force = Vector3.ClampMagnitude(force, 0.75f * lift); force.y = lift;

            // ── The trunk upright and looking ahead ──
            var pelvis = this[Part.Pelvis];
            float lean = Mathf.Clamp(Vector3.Dot(Wish, ahead) * 0.05f, -0.08f, 0.12f);
            Vector3 off2 = Joint.Log(Turn.Unit(heading * Turn.About(Vector3.right, lean) * Turn.Back(pelvis.Rotation)));
            Vector3 straighten = Vector3.ClampMagnitude(off2 * 700f - pelvis.Spin * 70f, 220f);

            for (int s = 0; s < 2; s++)
            {
                if (Mood == Mood.Stepping && s == Swing) continue;
                Vector3 f = force * share[s], foot = under[s]; foot.y = Ground;
                for (int k = 0; k < 3; k++)
                {
                    var j = J(Leg(s, k));
                    Vector3 torque = Vector3.Cross(j.Anchor - foot, f);
                    if (k == 0) torque -= straighten * share[s];
                    if (k == 1) { Vector3 axis = this[Leg(s, 0)].Rotation * Vector3.right; torque = axis * Vector3.Dot(axis, torque); }
                    j.Torque = Vector3.ClampMagnitude(torque, k == 2 ? 170f : 320f);
                }
                Hold(Leg(s, 0), J(Leg(s, 0)).Between, 0f, 6f, 60f);
                Hold(Leg(s, 1), J(Leg(s, 1)).Between, 0f, 5f, 60f);
                // A foot with no weight on it lies flat by itself
                Hold(Leg(s, 2), Turn.Unit(Turn.Back(this[Leg(s, 1)].Rotation) * heading), down[s] ? 15f : 60f, down[s] ? 3f : 6f, 60f);
            }

            // ── Arms and trunk ──
            float sway = 0f;
            if (Mood == Mood.Stepping) sway = Vector3.Dot(AnkleAt(1) - AnkleAt(0), ahead) * 0.8f;
            float danger = Mathf.Clamp01(((xi - rest).magnitude - 0.1f) * 4f) * (walking ? 0.2f : 1f);
            Hold(Part.Chest, new Vector3(0.02f, -sway * 0.12f, 0f), 600f, 45f, 220f);
            Hold(Part.Head, Vector3.zero, 60f, 5f, 40f);
            Hold(Part.ArmL, new Vector3(-sway - 0.3f * danger, 0f, -0.12f - 0.9f * danger), 60f, 6f, 50f); Hold(Part.ArmR, new Vector3(sway - 0.3f * danger, 0f, 0.12f + 0.9f * danger), 60f, 6f, 50f);
            Hold(Part.HandL, new Vector3(-0.35f - 0.4f * danger, 0f, 0f), 30f, 3f, 30f); Hold(Part.HandR, new Vector3(-0.35f - 0.4f * danger, 0f, 0f), 30f, 3f, 30f);

            // ── Steps ──
            if (Mood == Mood.Standing)
            {
                calm = Flat(Speed - GroundSpeed).magnitude < 0.12f ? calm + dt : 0f;
                float lost = (xi - Closest(xi)).magnitude;
                Vector3 feet = b - a; float across = Vector3.Dot(feet, right), along = Vector3.Dot(feet, ahead);
                float yaw = Mathf.Max(Astray(0), Astray(1));
                bool untidy = (calm > 0.35f || tidy >= 0) && (Mathf.Abs(across - Width) > 0.09f || Mathf.Abs(along) > 0.09f || yaw > 0.2f);
                if (Steps && (down[0] || down[1]) && (lost > 0.012f || walking || untidy))
                {
                    // The foot on the side it is going to, or the one left behind
                    float side = Vector3.Dot(xi - rest, right), front = Vector3.Dot(xi - rest, ahead);
                    bool sideways = Mathf.Abs(side) > 0.6f * Mathf.Abs(front) && Mathf.Abs(side) > 0.02f;
                    int foot = sideways ? (side > 0f == across < Width * 1.6f ? 1 : 0) : along * front > 0f ? 0 : 1;
                    if (lost > 0.012f || walking) { tidy = -1; Begin(foot, !walking); }
                    else if (tidy < 0) tidy = (xi - a).magnitude > (xi - b).magnitude ? 0 : 1;
                }
                else if (!untidy && calm > 0.5f) tidy = -1;
                if (Mood == Mood.Standing && tidy >= 0 && (xi - rest).magnitude < 0.03f && down[1 - tidy]) { int foot = tidy; tidy = -1; Begin(foot); }
            }
            else Step(dt, omega, xi, right, ahead, heading, walking);
        }

        float Astray(int side) { Vector3 f = this[Leg(side, 2)].Rotation * Vector3.forward; return Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, Heading * Mathf.Rad2Deg)) * Mathf.Deg2Rad; }

        void Begin(int foot, bool soon = false) { lasts = soon ? Hurry : StepTime; Mood = Mood.Stepping; Swing = foot; phase = 0f; liftOff = AnkleAt(foot); calm = 0f; Foothold = Sole(foot); Taken++; }

        /// <summary> On one foot, the pressure steers a little towards where the point should be when the other lands </summary>
        Vector3 StanceAim(int s, Vector3 xi, float omega, bool walking, Vector3 right, Vector3 ahead) =>
            walking || (xi - Flat(Sole(s))).magnitude < 0.12f ? Flat(Sole(s)) : xi;

        /// <summary> The nearest place under a foot, a little in from its edge </summary>
        Vector3 Inside(int side, Vector3 p)
        {
            var f = this[Leg(side, 2)]; Vector3 l = Turn.Back(f.Rotation) * (p - Flat(f.Position)); l.y = 0f;
            l.x = Mathf.Clamp(l.x, -0.036f, 0.036f); l.z = Mathf.Clamp(l.z, -0.105f, 0.105f);
            return Flat(f.Position) + Flat(f.Rotation * l);
        }

        /// <summary> The nearest point to p that the pressure can reach with both feet down </summary>
        Vector3 Closest(Vector3 p)
        {
            Vector3 a = Flat(Sole(0)), b = Flat(Sole(1)), line = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, line) / Mathf.Max(1e-4f, line.sqrMagnitude));
            Vector3 off = p - (a + line * t);
            return Inside(0, a + off) * (1f - t) + Inside(1, b + off) * t;
        }

        void Step(float dt, float omega, Vector3 xi, Vector3 right, Vector3 ahead, Quaternion heading, bool walking)
        {
            phase += dt / lasts;
            int stance = 1 - Swing; Vector3 foot = Flat(Sole(stance)); float outwards = Swing == 0 ? -1f : 1f;
            if (phase < 0.8f)
            {
                // Where the point will be when the foot lands: it runs away from the pressure faster and faster
                float left = (1f - phase) * lasts, grow = Mathf.Exp(omega * left), whole = Mathf.Exp(omega * lasts);
                Vector3 landing = Flat(Pressure) + (xi - Flat(Pressure)) * grow + Flat(GroundSpeed) * left;
                Vector3 to = landing - (walking ? Flat(Wish) + ahead * trim : Vector3.zero) * (lasts / (whole - 1f)) + right * (outwards * Width / (whole + 1f));
                // As far as a leg goes, and without crossing the other
                Vector3 d = to - foot; float x = Vector3.Dot(d, right) * outwards, z = Vector3.Dot(d, ahead);
                x = Mathf.Clamp(x, 0.13f, 0.62f); z = Mathf.Clamp(z, -0.6f, 0.75f);
                Foothold = foot + right * (x * outwards) + ahead * z + Vector3.up * Ground;
            }
            float t = Mathf.Clamp01(phase / 0.92f), ease = t * t * (3f - 2f * t);
            Vector3 at = Vector3.Lerp(liftOff, Foothold + Vector3.up * Ankle - ahead * 0.045f, ease);
            at.y = Mathf.Lerp(liftOff.y, Ground + Ankle, ease) + 0.1f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t)) - Mathf.Max(0f, phase - 0.92f) * 0.25f;
            Reach(Swing, at, heading, 700f, 45f, 260f);
            bool landed = down[Swing] && phase > 0.55f;
            if (landed || phase > 1.8f)
            {
                int other = 1 - Swing; Mood = Mood.Standing; Swing = -1; calm = 0f;
                // It learns by how much its steps fall short of what it was asked for
                if (walking && Clock - landedWhen < StepTime * 2.5f)
                {
                    Vector3 went = Flat(Centre - landedAt) / (Clock - landedWhen) - Flat(GroundSpeed);
                    trim = Mathf.Clamp(trim + 0.3f * Vector3.Dot(Wish - went, ahead), -1.6f, 1.6f);
                }
                else trim = 0f;
                landedAt = Centre; landedWhen = Clock;
                if (walking) Begin(other);
            }
        }

        /// <summary> A leg to a place: two bones and a triangle </summary>
        void Reach(int side, Vector3 ankle, Quaternion heading, float stiff, float damp, float most)
        {
            var pelvis = this[Part.Pelvis]; Vector3 hip = J(Leg(side, 0)).Anchor, d = ankle - hip;
            float far = Mathf.Clamp(d.magnitude, 0.25f, (Thigh + Shin) * 0.998f); d.Normalize();
            Vector3 x = heading * Vector3.right; x = (x - d * Vector3.Dot(x, d)).normalized;
            float knee = Mathf.PI - Mathf.Acos(Mathf.Clamp((Thigh * Thigh + Shin * Shin - far * far) / (2f * Thigh * Shin), -1f, 1f));
            var leg = Turn.FromAxes(x, -d, Vector3.Cross(x, -d));
            var thigh = Turn.Unit(leg * Turn.About(Vector3.right, -knee / 2f)); var shin = Turn.Unit(thigh * Turn.About(Vector3.right, knee));
            Hold(Leg(side, 0), Turn.Unit(Turn.Back(pelvis.Rotation) * thigh), stiff, damp, most);
            Hold(Leg(side, 1), new Vector3(knee, 0f, 0f), stiff * 0.7f, damp * 0.6f, most);
            Hold(Leg(side, 2), Turn.Unit(Turn.Back(shin) * heading), 80f, 6f, 60f);
        }

        // ───────────────────────────── Falling and getting up ─────────────────────────────

        void Fall(float dt)
        {
            if (Covers)
            {
                // Arms towards the ground, elbows and knees that give, chin in
                Vector3 local = Turn.Back(this[Part.Chest].Rotation) * away; float front = local.z, side = local.x;
                Relax(0f, 4f);
                Hold(Part.Chest, new Vector3(front > 0f ? 0.1f : 0.6f, 0f, 0f), 150f, 15f, 120f);
                Hold(Part.Head, new Vector3(front > 0f ? -0.45f : 0.65f, 0f, Mathf.Clamp(side, -1f, 1f) * 0.4f), 120f, 8f, 60f);
                float reach = front > 0.3f ? -1.5f : front < -0.3f ? 0.75f : -0.6f;
                Hold(Part.ArmL, new Vector3(reach, 0f, -0.35f - Mathf.Max(0f, -side) * 0.9f), 250f, 25f, 200f); Hold(Part.ArmR, new Vector3(reach, 0f, 0.35f + Mathf.Max(0f, side) * 0.9f), 250f, 25f, 200f);
                Hold(Part.HandL, new Vector3(-0.9f, 0f, 0f), 250f, 25f, 200f); Hold(Part.HandR, new Vector3(-0.9f, 0f, 0f), 250f, 25f, 200f);
                for (int s = 0; s < 2; s++) { Hold(Leg(s, 0), new Vector3(-0.5f, 0f, 0f), 60f, 9f, 70f); Hold(Leg(s, 1), new Vector3(0.8f, 0f, 0f), 60f, 9f, 70f); Hold(Leg(s, 2), Vector3.zero, 15f, 2f, 20f); }
            }
            else Relax(0f, 1.5f);
            float fast = 0f; foreach (var b in Parts) fast = Mathf.Max(fast, b.Velocity.magnitude);
            calm = fast < 0.35f ? calm + dt : 0f;
            if (calm > 0.3f) Mood = Mood.Lying;
            if (Crane && calm > 1.2f) { Mood = Mood.Lifted; calm = 0f; Hook = Strap; }
        }

        Vector3 Strap => this[Part.Chest].Position + this[Part.Chest].Rotation * new Vector3(0f, 0.2f, -0.06f);

        /// <summary> Getting up is another matter: a crane takes it by the back and sets it on its feet. The only force from outside </summary>
        void Rise(float dt)
        {
            float top = Ground + 1.47f + 0.05f, soft = 1f; calm += dt;
            for (int s = 0; s < 2; s++) { Hold(Leg(s, 0), new Vector3(-0.06f, 0f, 0f), 200f, 20f, 160f); Hold(Leg(s, 1), new Vector3(0.12f, 0f, 0f), 200f, 20f, 160f); Hold(Leg(s, 2), Turn.Unit(Turn.Back(this[Leg(s, 1)].Rotation) * Turn.About(Vector3.up, Yaw)), 40f, 5f, 40f); }
            Hold(Part.Chest, Vector3.zero, 300f, 30f, 200f); Hold(Part.Head, Vector3.zero, 40f, 5f, 40f);
            Hold(Part.ArmL, new Vector3(0f, 0f, -0.15f), 25f, 5f, 40f); Hold(Part.ArmR, new Vector3(0f, 0f, 0.15f), 25f, 5f, 40f); Hold(Part.HandL, new Vector3(-0.2f, 0f, 0f), 10f, 2f, 20f); Hold(Part.HandR, new Vector3(-0.2f, 0f, 0f), 10f, 2f, 20f);
            var chest = this[Part.Chest]; Vector3 strap = Strap, arm = strap - chest.Position;
            float rise = calm < 3f ? top : top - (calm - 3f) * 0.08f;
            Hook = new Vector3(Hook.x, Mathf.MoveTowards(Hook.y, rise, 0.75f * dt), Hook.z);
            Vector3 v = chest.Velocity + Vector3.Cross(chest.Spin, arm);
            Vector3 f = (Hook - strap) * 9000f - v * 900f; f = Vector3.ClampMagnitude(f, Mass * 9.81f * 2f) * soft;
            if (f.y < 0f) f.y = 0f;
            chest.Velocity += f * (chest.InvMass * dt); chest.Spin += chest.Turned(Vector3.Cross(arm, f)) * dt;
            // Hands on its shoulders so that it does not swing
            foreach (var b in new[] { chest, this[Part.Pelvis] })
            {
                Vector3 t = Vector3.Cross(b.Rotation * Vector3.up, Vector3.up) * 60f - b.Spin * 14f;
                b.Spin += b.Turned(t) * dt;
            }
            Heading = Yaw;
            bool straight = (chest.Rotation * Vector3.up).y > 0.985f && (this[Part.Pelvis].Rotation * Vector3.up).y > 0.97f;
            if (calm > 1.5f && straight && down[0] && down[1] && Speed.magnitude < 0.15f && load[0] + load[1] > 0f) { Mood = Mood.Standing; calm = 0f; HeadHit = 0f; }
            else if (calm > 9f) { Mood = Mood.Lying; calm = 0f; }
        }

        float Yaw { get { Vector3 f = this[Part.Pelvis].Rotation * Vector3.forward; return Mathf.Atan2(f.x, f.z); } }

        /// <summary> A blow: kg·m/s on a piece </summary>
        public void Blow(Part p, Vector3 impulse) { var b = this[p]; b.Velocity += impulse * b.InvMass; }
    }
}
