// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Afloat
{
    /// <summary> Something carried on board, fixed where it is </summary>
    public struct Load { public Vector3 At, Size; public float Mass; }

    /// <summary> A centreboard, a keel or a rudder: a small wing under water </summary>
    public sealed class Fin
    {
        public Vector3 At;
        public float Area, Aspect = 3f, Angle;
        public bool Steers;
    }

    /// <summary> Sail as a wing on a mast. The wind holds the boom to leeward as far as the sheet lets it </summary>
    public sealed class Sail
    {
        public float Area, Aspect = 3f, Height, Mast, Foot;
        /// <summary> How far out the sheet lets the boom go, radians </summary>
        public float Sheet = 0.5f;
        /// <summary> Where it is now: positive to starboard </summary>
        public float Boom, Attack;
        public Vector3 Force, At;
    }

    /// <summary> A space inside the hull, closed to its neighbours, that water can fill </summary>
    public sealed class Compartment
    {
        public Solid Space;
        public Vector3 Hole, Hatch;
        public float HoleArea, HatchArea = 0.12f, Water, Level, Inflow;
        public Vector3 Centre;
        public Vector3[] World;
    }

    /// <summary> A rigid hull on the sea </summary>
    public sealed class Body
    {
        public Solid Hull;
        public Lines Lines;
        public bool Shaped;
        public string Name = "";

        // State: G is where the centre of mass is, Spin is in the boat's frame
        public Vector3 Position, Velocity, Spin;
        public Quaternion Turn = Quaternion.identity;

        public float Mass, BareMass;
        public Vector3 Gravity, BareGravity, Inertia, BareInertia;
        /// <summary> Water that has to move with the hull, as a fraction of its own mass and inertia (axes x, y, z of the boat) </summary>
        public Vector3 Added = new Vector3(0.5f, 0.8f, 0.08f), AddedSpin = new Vector3(0.6f, 0.1f, 0.2f);
        public float Friction = 1f, Pressure = 0.55f, Suction = 0.25f, Radiation = 0.25f, Slam = 0.6f;

        /// <summary> What bilge keels and the waves it makes take from pitch, yaw and roll, N m s </summary>
        public Vector3 Damping;

        public readonly List<Load> Loads = new List<Load>();
        public readonly List<Fin> Fins = new List<Fin>();
        public readonly List<Sail> Sails = new List<Sail>();
        public readonly List<Compartment> Compartments = new List<Compartment>();

        // Engine
        public float Thrust, Pitch = 9f, Throttle, Helm, HelmRange = 0.6f;
        public Vector3 Propeller;
        // Crew leaning out of a dinghy: -1 to port, 1 to starboard
        public float Crew, CrewMass, CrewReach;

        // What the last step measured
        public Vector3 Buoyancy, BuoyancyMoment, Drag;
        public float WetArea, Push, Displacement;
        public readonly List<(Vector3 at, Vector3 force)> Forces = new List<(Vector3, Vector3)>();
        public bool Record, Held;
        public float Bed = -30f;

        Vector3[] world, flow;
        float[] depth, wet, level, fromX, fromZ;
        int turn;

        public Vector3 Origin => Position - Turn * Gravity;
        public Vector3 ToWorld(Vector3 local) => Position + Turn * (local - Gravity);
        public Vector3 ToLocal(Vector3 at) => Quaternion.Inverse(Turn) * (at - Position) + Gravity;
        public Vector3 Forward => Turn * Vector3.forward;
        public float Yaw { get { var f = Forward; return Mathf.Atan2(f.x, f.z); } }
        /// <summary> Positive to starboard, radians </summary>
        public float Heel { get { var r = Turn * Vector3.right; var u = Turn * Vector3.up; return Mathf.Atan2(-r.y, u.y); } }
        public float Trim { get { var f = Forward; return Mathf.Atan2(f.y, Mathf.Sqrt(f.x * f.x + f.z * f.z)); } }
        public float Speed => Vector3.Dot(Velocity, Forward);
        public Vector3 PointVelocity(Vector3 at) => Velocity + Vector3.Cross(Turn * Spin, at - Position);
        public float TotalMass { get { float m = Mass; foreach (var c in Compartments) m += c.Water * Sea.Density; return m; } }

        public Body() { }

        /// <summary> A solid of a given mass with its weight at <paramref name="gravity"/> (hull coordinates) </summary>
        public Body(Solid hull, float mass, Vector3 gravity, Vector3 gyration = default)
        {
            Hull = hull; BareMass = mass; BareGravity = gravity;
            Vector3 size = hull.High - hull.Low;
            if (gyration == default) gyration = new Vector3(Mathf.Sqrt((size.y * size.y + size.z * size.z) / 12f), Mathf.Sqrt((size.x * size.x + size.z * size.z) / 12f), Mathf.Sqrt((size.x * size.x + size.y * size.y) / 12f));
            BareInertia = new Vector3(gyration.x * gyration.x, gyration.y * gyration.y, gyration.z * gyration.z) * mass;
            Weigh();
            Position = gravity;
        }

        /// <summary> Mass, centre of mass and inertia with what is on board. The hull stays where it is </summary>
        public void Weigh()
        {
            Vector3 origin = Origin;
            float m = BareMass; Vector3 sum = BareGravity * BareMass;
            foreach (var l in Loads) { m += l.Mass; sum += l.At * l.Mass; }
            var g = sum / m;
            Vector3 I = BareInertia + Spread(BareGravity - g) * BareMass;
            foreach (var l in Loads)
            {
                var s = l.Size;
                I += Spread(l.At - g) * l.Mass + new Vector3(s.y * s.y + s.z * s.z, s.x * s.x + s.z * s.z, s.x * s.x + s.y * s.y) * (l.Mass / 12f);
            }
            Mass = m; Gravity = g; Inertia = I; Position = origin + Turn * g;
        }

        static Vector3 Spread(Vector3 r) => new Vector3(r.y * r.y + r.z * r.z, r.x * r.x + r.z * r.z, r.x * r.x + r.y * r.y);

        /// <summary> Puts it down with its hull origin at <paramref name="origin"/>, still </summary>
        public Body Place(Vector3 origin, float yaw = 0f, float heel = 0f)
        {
            Turn = Quaternion.AngleAxis(yaw * Mathf.Rad2Deg, Vector3.up) * Quaternion.AngleAxis(-heel * Mathf.Rad2Deg, Vector3.forward);
            Position = origin + Turn * Gravity; Velocity = Spin = Vector3.zero;
            if (wet != null) { Array.Clear(wet, 0, wet.Length); world = null; }
            return this;
        }

        public void Step(Sea sea, float dt, Vector3 wind = default)
        {
            var points = Hull.Points; var tri = Hull.Triangles;
            bool fresh = world == null || world.Length != points.Length;
            if (fresh)
            {
                world = new Vector3[points.Length]; flow = new Vector3[points.Length]; depth = new float[points.Length];
                level = new float[points.Length]; fromX = new float[points.Length]; fromZ = new float[points.Length]; wet = new float[tri.Length / 3];
            }
            // The water under each point is looked up every other step: it moves much slower than that
            bool look = !sea.Flat && (fresh || (turn++ & 1) == 0);
            bool first = true;
            for (int i = 0; i < points.Length; i++)
            {
                world[i] = Turn * (points[i] - Gravity);
                Vector3 at = world[i] + Position;
                if (look)
                {
                    if (fresh) { sea.Track(at.x, at.z, ref fromX[i], ref fromZ[i], out _); sea.Track(at.x, at.z, ref fromX[i], ref fromZ[i], out _); }
                    level[i] = sea.Track(at.x, at.z, ref fromX[i], ref fromZ[i], out flow[i]);
                }
                if (sea.Flat) { level[i] = 0f; flow[i] = Vector3.zero; }
                depth[i] = level[i] - at.y;
                if (depth[i] > 0f) first = false;
            }

            Vector3 force = new Vector3(0f, -Mass * Sea.G, 0f), moment = Vector3.zero, lift = Vector3.zero, liftMoment = Vector3.zero, drag = Vector3.zero;
            Forces.Clear(); float area = 0f; Vector3 spin = Turn * Spin;
            // Resistance of a flat plate with a turbulent layer (ITTC 1957)
            float run = Mathf.Max(1f, Hull.High.z - Hull.Low.z), reynolds = Mathf.Max(1e5f, Velocity.magnitude * run / 1.19e-6f);
            float log = (float)Math.Log10(reynolds) - 2f, cf = 0.075f / (log * log) * Friction;

            if (!first)
                for (int t = 0; t < tri.Length; t += 3)
                {
                    int i = tri[t], j = tri[t + 1], k = tri[t + 2];
                    var cut = Wet.Cut(world[i], world[j], world[k], depth[i], depth[j], depth[k]);
                    float before = wet[t / 3]; wet[t / 3] = cut.Size;
                    if (cut.Size <= 1e-7f) continue;
                    lift += cut.Force; liftMoment += cut.Moment; area += cut.Size;
                    float whole = cut.Area.magnitude;
                    if (whole < 1e-7f) continue;
                    Vector3 n = cut.Area / whole, v = Velocity + Vector3.Cross(spin, cut.Centre);
                    // The orbits of the waves die out going down
                    if (!sea.Flat) v -= (flow[i] + flow[j] + flow[k]) * (Mathf.Exp(-0.25f * Mathf.Max(0f, -Position.y - cut.Centre.y)) / 3f);
                    float vn = Vector3.Dot(v, n); Vector3 vt = v - n * vn;
                    Vector3 f = vt * (-0.5f * Sea.Density * cf * cut.Size * vt.magnitude);
                    float push = vn > 0f ? -(Pressure * 0.5f * vn * vn + Radiation * vn) : Suction * 0.5f * vn * vn - Radiation * vn;
                    // Slamming: the water that a panel has to get moving as it goes in
                    float grown = cut.Size - before;
                    if (vn > 0f && grown > 0f && !Held) push -= Mathf.Min(Slam * Mathf.Sqrt(cut.Size) * grown / dt * vn, vn * cut.Size / dt * 0.1f);
                    f += n * (push * Sea.Density * cut.Size);
                    drag += f; moment += Vector3.Cross(cut.Centre, f);
                    if (Record) Forces.Add((cut.Centre + Position, cut.Force + f));
                }
            Buoyancy = lift; BuoyancyMoment = liftMoment; WetArea = area;
            Displacement = lift.y / (Sea.Density * Sea.G);
            force += lift; moment += liftMoment;

            if (area > 0f) moment -= Turn * new Vector3(Damping.x * Spin.x, Damping.y * Spin.y, Damping.z * Spin.z);

            Flood(sea, dt, ref force, ref moment, out float water, out Vector3 waterInertia);
            Wings(sea, wind, ref force, ref moment, out Vector3 fins);
            Drag = drag + fins;
            Engine(sea, ref force, ref moment);
            if (CrewMass > 0f) moment += Vector3.Cross(Turn * new Vector3(Crew * CrewReach, 0f, 0f), new Vector3(0f, -CrewMass * Sea.G, 0f));
            force += drag;
            // The bottom of the harbour
            for (int i = 0; i < points.Length; i++)
            {
                float under = Bed - (world[i].y + Position.y);
                if (under <= 0f) continue;
                Vector3 v = Velocity + Vector3.Cross(spin, world[i]);
                Vector3 f = (new Vector3(0f, under * 40f - v.y * 6f, 0f) - new Vector3(v.x, 0f, v.z) * 3f) * (Mass / points.Length * 4f);
                force += f; moment += Vector3.Cross(world[i], f);
            }
            if (Held) return;

            // Semi-implicit Euler with the added water in each of the boat's own directions
            Quaternion back = Quaternion.Inverse(Turn);
            Vector3 local = back * force, mass = new Vector3(Mass * (1f + Added.x) + water, Mass * (1f + Added.y) + water, Mass * (1f + Added.z) + water);
            Velocity += Turn * new Vector3(local.x / mass.x, local.y / mass.y, local.z / mass.z) * dt;
            Vector3 I = new Vector3(Inertia.x * (1f + AddedSpin.x), Inertia.y * (1f + AddedSpin.y), Inertia.z * (1f + AddedSpin.z)) + waterInertia;
            Vector3 m = back * moment - Vector3.Cross(Spin, new Vector3(I.x * Spin.x, I.y * Spin.y, I.z * Spin.z));
            Spin += new Vector3(m.x / I.x, m.y / I.y, m.z / I.z) * dt;
            Position += Velocity * dt;
            float rate = Spin.magnitude;
            if (rate > 1e-7f) Turn = Quaternion.Normalize(Turn * Quaternion.AngleAxis(rate * dt * Mathf.Rad2Deg, Spin / rate));
        }

        // ───────────────────────────── Water inside ─────────────────────────────

        /// <summary> Water through a hole: Q = Cd a √(2 g Δh) </summary>
        static float Orifice(float area, float head) => 0.6f * area * Mathf.Sqrt(2f * Sea.G * Mathf.Abs(head)) * Mathf.Sign(head);

        void Flood(Sea sea, float dt, ref Vector3 force, ref Vector3 moment, out float water, out Vector3 inertia)
        {
            water = 0f; inertia = Vector3.zero;
            foreach (var c in Compartments)
            {
                c.World ??= new Vector3[c.Space.Points.Length];
                float low = float.MaxValue, high = float.MinValue;
                for (int i = 0; i < c.World.Length; i++) { c.World[i] = ToWorld(c.Space.Points[i]); low = Mathf.Min(low, c.World[i].y); high = Mathf.Max(high, c.World[i].y); }
                c.Inflow = 0f;
                c.Inflow += Through(sea, c, c.Hole, c.HoleArea);
                c.Inflow += Through(sea, c, c.Hatch, c.HatchArea);
                c.Water = Mathf.Clamp(c.Water + c.Inflow * dt, 0f, c.Space.Volume);
                if (c.Water <= 1e-4f) { c.Level = low; continue; }
                // The water lies level whatever the boat does: find the height that holds this much
                float a = low, b = high, va = -c.Water, vb = c.Space.Volume - c.Water, level = Mathf.Clamp(c.Level, low, high);
                var under = default(Displaced);
                for (int i = 0; i < 24; i++)
                {
                    under = Displaced.Under(c.World, c.Space.Triangles, level);
                    float off = under.Volume - c.Water;
                    if (Mathf.Abs(off) < c.Space.Volume * 2e-5f) break;
                    if (off < 0f) { a = level; va = off; } else { b = level; vb = off; }
                    float next = a + (b - a) * (-va / (vb - va));
                    level = i < 6 && next > a && next < b ? next : (a + b) / 2f;
                }
                c.Level = level; c.Centre = under.Centre;
                var weight = new Vector3(0f, -c.Water * Sea.Density * Sea.G, 0f);
                force += weight; moment += Vector3.Cross(c.Centre - Position, weight);
                water += c.Water * Sea.Density;
                inertia += Spread(Quaternion.Inverse(Turn) * (c.Centre - Position)) * (c.Water * Sea.Density);
            }
        }

        float Through(Sea sea, Compartment c, Vector3 hole, float area)
        {
            if (area <= 0f) return 0f;
            Vector3 at = ToWorld(hole);
            float outside = Mathf.Max(0f, sea.Height(at.x, at.z) - at.y), inside = c.Water > 1e-4f ? Mathf.Max(0f, c.Level - at.y) : 0f;
            float head = outside - inside;
            return Mathf.Abs(head) < 1e-4f ? 0f : Orifice(area, head);
        }

        /// <summary> Opens or shuts the space between compartments: one hold or several </summary>
        public void Bulkheads(int count, float holeArea = 0f)
        {
            float water = 0f; var holes = new List<(Vector3, float)>();
            foreach (var c in Compartments) { water += c.Water; if (c.HoleArea > 0f) holes.Add((c.Hole, c.HoleArea)); }
            Compartments.Clear();
            for (int i = 0; i < count; i++)
            {
                float a = -0.9f + 1.8f * i / count, b = -0.9f + 1.8f * (i + 1) / count, s = (a + b) / 2f;
                var space = Lines.Make(i == 0 ? -1f : a, i == count - 1 ? 1f : b, Mathf.Max(3, 20 / count), 4, 0.97f);
                Compartments.Add(new Compartment
                {
                    Space = space, Water = water * space.Volume / Hull.Volume,
                    Hole = new Vector3(Lines.Width(s, 0.25f), 0.25f, s * Lines.Length / 2f), Hatch = new Vector3(0f, Lines.Deck(s), s * Lines.Length / 2f),
                });
            }
            foreach (var (at, size) in holes)
            {
                var c = Holding(at.z / (Lines.Length / 2f));
                c.Hole = at; c.HoleArea = Mathf.Max(c.HoleArea, size);
            }
        }

        Compartment Holding(float s) => Compartments[Mathf.Clamp(Mathf.FloorToInt((s + 0.9f) / 1.8f * Compartments.Count), 0, Compartments.Count - 1)];

        // ───────────────────────────── Wings and engine ─────────────────────────────

        /// <summary> Lift and drag of a thin wing: attached flow up to the stall, a flat plate beyond </summary>
        public static void Wing(float attack, float aspect, out float cl, out float cd)
        {
            float a = Mathf.Abs(attack), s = Mathf.Sin(a), c = Mathf.Cos(a);
            float attached = 2f * Mathf.PI / (1f + 2f / aspect) * a, plate = 1.1f * Mathf.Sin(2f * a);
            float stalled = Mathf.Clamp01((a - 0.3f) / 0.18f);
            cl = Mathf.Lerp(Mathf.Min(attached, 1.45f), plate, stalled);
            cd = 0.02f + Mathf.Lerp(cl * cl / (Mathf.PI * aspect * 0.9f), 1.2f * s * s, stalled);
        }

        void Wings(Sea sea, Vector3 wind, ref Vector3 force, ref Vector3 moment, out Vector3 drag)
        {
            drag = Vector3.zero;
            Quaternion back = Quaternion.Inverse(Turn);
            foreach (var fin in Fins)
            {
                Vector3 at = ToWorld(fin.At);
                float under = Mathf.Clamp01((sea.Height(at.x, at.z) - at.y) * 4f + 0.5f);
                if (under <= 0f) continue;
                Vector3 u = back * (sea.Flow(at) - PointVelocity(at));
                // The screw blows on the rudder behind it
                if (fin.Steers && Thrust > 0f && Throttle > 0f) u.z -= 2.2f * Throttle;
                float angle = fin.Steers ? Helm * HelmRange : 0f;
                float speed = Mathf.Sqrt(u.x * u.x + u.z * u.z);
                if (speed < 1e-4f) continue;
                Vector3 normal = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)), flow = new Vector3(u.x / speed, 0f, u.z / speed);
                float across = Mathf.Clamp(Vector3.Dot(flow, normal), -1f, 1f);
                float attack = Mathf.Atan2(Mathf.Abs(across), Mathf.Sqrt(1f - across * across));
                Wing(attack, fin.Aspect, out float cl, out float cd);
                Vector3 side = normal - flow * across;
                side = side.sqrMagnitude > 1e-8f ? side.normalized * Mathf.Sign(across) : Vector3.zero;
                Vector3 f = Turn * ((side * cl + flow * cd) * (0.5f * Sea.Density * fin.Area * speed * speed * under));
                force += f; moment += Vector3.Cross(at - Position, f); drag += f;
            }
            foreach (var sail in Sails)
            {
                var mast = new Vector3(0f, sail.Height, sail.Mast);
                Vector3 a = back * (wind - PointVelocity(ToWorld(mast)));
                float speed = Mathf.Sqrt(a.x * a.x + a.z * a.z);
                sail.Force = Vector3.zero;
                // Where the wind comes from, seen from the bow: positive to starboard
                float from = Mathf.Atan2(-a.x, -a.z), side = from >= 0f ? 1f : -1f;
                float boom = Mathf.Min(Mathf.Abs(from), sail.Sheet);
                sail.Boom = -side * boom; sail.Attack = Mathf.Abs(from) - boom;
                Vector3 centre = mast + new Vector3(Mathf.Sin(sail.Boom), 0f, -Mathf.Cos(sail.Boom)) * (sail.Foot * 0.4f);
                sail.At = ToWorld(centre);
                if (speed < 0.05f) continue;
                Wing(sail.Attack, sail.Aspect, out float cl, out float cd);
                Vector3 flow = new Vector3(a.x / speed, 0f, a.z / speed), lift = new Vector3(-Mathf.Cos(from) * side, 0f, Mathf.Sin(from) * side);
                if (sail.Attack < 1e-3f) cd = 0.08f;
                Vector3 f = Turn * ((lift * cl + flow * (cd + 0.03f)) * (0.5f * 1.22f * sail.Area * speed * speed));
                sail.Force = f; force += f; moment += Vector3.Cross(sail.At - Position, f);
            }
        }

        /// <summary> Push of the screw at a speed: less the faster the water already goes </summary>
        public float ThrustAt(float speed) => Throttle * Thrust * (Throttle > 0f ? Mathf.Clamp01(1f - Mathf.Max(0f, speed) / Pitch) : 0.5f);

        void Engine(Sea sea, ref Vector3 force, ref Vector3 moment)
        {
            Push = 0f;
            if (Thrust <= 0f) return;
            Vector3 at = ToWorld(Propeller);
            if (sea.Height(at.x, at.z) < at.y) return; // out of the water it only spins
            Push = ThrustAt(Speed);
            Vector3 f = Forward * Push;
            force += f; moment += Vector3.Cross(at - Position, f);
        }

        /// <summary> Kinetic energy, with the water that goes along, plus weight and buoyancy on flat water </summary>
        public float Energy()
        {
            Vector3 v = Quaternion.Inverse(Turn) * Velocity;
            float kinetic = 0.5f * Mass * ((1f + Added.x) * v.x * v.x + (1f + Added.y) * v.y * v.y + (1f + Added.z) * v.z * v.z)
                + 0.5f * (Inertia.x * (1f + AddedSpin.x) * Spin.x * Spin.x + Inertia.y * (1f + AddedSpin.y) * Spin.y * Spin.y + Inertia.z * (1f + AddedSpin.z) * Spin.z * Spin.z);
            var points = new Vector3[Hull.Points.Length];
            for (int i = 0; i < points.Length; i++) points[i] = ToWorld(Hull.Points[i]);
            var under = Displaced.Under(points, Hull.Triangles, 0f);
            return kinetic + Mass * Sea.G * Position.y - Sea.Density * Sea.G * under.Volume * under.Centre.y;
        }
    }
}
