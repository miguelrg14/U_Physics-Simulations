// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.StickyMembrane
{
    /// <summary> What ends a bond between the sheet and the ball </summary>
    public enum BreakRule
    {
        /// <summary> The bond carries more force than its strength: the glue lets go where it is loaded </summary>
        Force,
        /// <summary> The point has moved further than a fixed distance from where it started, as in the thesis this demo grew from </summary>
        Stretch
    }

    public sealed class StickySettings
    {
        public int Size = 41; // points per side
        public float Width = 2.4f; // metres
        public float Stiffness = 300f; // N/m: force per unit of strain of a strip one metre wide
        public float Density = 0.3f; // kg/m²
        public float Tack = 2500f; // Pa: what the glue holds per square metre once cured
        public float Cure = 0.3f; // s: the glue reaches 63% of its strength after this long in contact
        public float Grab = 0.15f; // the share of the strength it has the moment it touches
        public float GlueCompliance = 1e-4f; // m/N
        public int Substeps = 16;
        public float Gravity = 9.81f;
        public float Damping = 1.5f; // 1/s
        public BreakRule Rule = BreakRule.Force;
        public float StretchLimit = 0.3f; // m, for the stretch rule
        public float Radius = 0.4f;
    }

    /// <summary>
    ///     A stretchy sheet held in a square frame, and a ball that it sticks to. The sheet is solved with XPBD: every
    ///     link and every glue bond is a constraint with a compliance in metres per newton, so its force is measured in
    ///     newtons and does not depend on the step. Glue grows stronger the longer it touches, and a bond fails when the
    ///     force it carries passes its strength. Load gathers where the sheet leaves the ball, so the sheet peels from
    ///     the rim inwards
    /// </summary>
    public sealed class Membrane
    {
        public readonly StickySettings Settings;
        public readonly int N;
        public readonly float Spacing;
        public readonly Vector3[] X, Rest, Velocity;
        readonly Vector3[] previous;
        readonly float[] w;

        // Links: two points, a length and a compliance
        readonly int[] la, lb;
        readonly float[] length, compliance;
        public readonly float[] Strain; // per point, the largest stretch of its links, for colouring

        // Glue, one bond per point at most
        public readonly bool[] Bonded, Spent;
        public readonly Vector3[] Anchor; // on the ball, relative to its centre, where the point touched
        public readonly float[] Age, Force, Flash;

        public Vector3 Ball;
        public float Time;
        public int Breaks, Bonds;
        public Vector3 Pull; // what the sheet does to the ball, newtons: glue pulling and contact pushing
        /// <summary> Every break so far: which point, when, and how far it was from the ball's axis </summary>
        public readonly List<(int point, float time, float radius)> Broken = new List<(int, float, float)>();

        public Membrane(StickySettings s, Vector3 ball)
        {
            Settings = s;
            N = s.Size;
            Spacing = s.Width / (N - 1);
            int count = N * N;
            X = new Vector3[count];
            Rest = new Vector3[count];
            Velocity = new Vector3[count];
            previous = new Vector3[count];
            w = new float[count];
            Strain = new float[count];
            Bonded = new bool[count];
            Spent = new bool[count];
            Anchor = new Vector3[count];
            Age = new float[count];
            Force = new float[count];
            Flash = new float[count];
            float mass = s.Density * Spacing * Spacing;
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    int k = j * N + i;
                    X[k] = Rest[k] = new Vector3(-s.Width / 2f + i * Spacing, -s.Width / 2f + j * Spacing, 0f);
                    bool edge = i == 0 || j == 0 || i == N - 1 || j == N - 1;
                    w[k] = edge ? 0f : 1f / mass;
                }

            var a = new List<int>();
            var b = new List<int>();
            var kind = new List<float>();
            void Link(int i0, int j0, int i1, int j1, float soft)
            {
                if (i1 < 0 || j1 < 0 || i1 >= N || j1 >= N) return;
                a.Add(j0 * N + i0);
                b.Add(j1 * N + i1);
                kind.Add(soft);
            }
            // Along the grid, across the diagonals against shear, and two apart against folding
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    Link(i, j, i + 1, j, 1f);
                    Link(i, j, i, j + 1, 1f);
                    Link(i, j, i + 1, j + 1, 2f);
                    Link(i + 1, j, i, j + 1, 2f);
                    Link(i, j, i + 2, j, 40f);
                    Link(i, j, i, j + 2, 40f);
                }
            la = a.ToArray();
            lb = b.ToArray();
            length = new float[la.Length];
            compliance = new float[la.Length];
            for (int c = 0; c < la.Length; c++)
            {
                length[c] = (Rest[la[c]] - Rest[lb[c]]).magnitude;
                compliance[c] = kind[c];
            }
            Ball = ball;
        }

        public float Mass => Settings.Density * Spacing * Spacing;

        /// <summary> What a bond can carry after this long in contact </summary>
        public float Strength(float age) => Settings.Tack * Spacing * Spacing * (Settings.Grab + (1f - Settings.Grab) * (1f - Mathf.Exp(-age / Mathf.Max(1e-4f, Settings.Cure))));

        /// <summary> Moves the ball in a straight line to <paramref name="to"/> over <paramref name="dt"/> and steps the sheet with it </summary>
        public void Step(float dt, Vector3 to)
        {
            var s = Settings;
            int steps = Mathf.Max(1, s.Substeps);
            float h = dt / steps, h2 = h * h, R = s.Radius, skin = 0.15f * Spacing;
            float stretchCompliance = 1f / Mathf.Max(1e-3f, s.Stiffness);
            var from = Ball;
            var gravity = new Vector3(0f, -s.Gravity, 0f);
            float keep = 1f / (1f + s.Damping * h);
            for (int k = 0; k < Flash.Length; k++) Flash[k] = Mathf.Max(0f, Flash[k] - dt);

            for (int step = 0; step < steps; step++)
            {
                Ball = Vector3.Lerp(from, to, (step + 1f) / steps);
                for (int k = 0; k < X.Length; k++)
                {
                    previous[k] = X[k];
                    if (w[k] == 0f) continue;
                    Velocity[k] = (Velocity[k] + gravity * h) * keep;
                    X[k] += Velocity[k] * h;
                }

                // The sheet
                for (int c = 0; c < la.Length; c++)
                {
                    int i = la[c], j = lb[c];
                    float wsum = w[i] + w[j];
                    if (wsum == 0f) continue;
                    var d = X[i] - X[j];
                    float l = d.magnitude;
                    if (l < 1e-7f) continue;
                    float alpha = compliance[c] * stretchCompliance / h2;
                    float dl = -(l - length[c]) / (wsum + alpha);
                    var n = d / l;
                    X[i] += n * (w[i] * dl);
                    X[j] -= n * (w[j] * dl);
                }

                // The ball: nothing goes through it, and what touches it may stick
                float glue = s.GlueCompliance / h2;
                Pull = Vector3.zero;
                Bonds = 0;
                for (int k = 0; k < X.Length; k++)
                {
                    if (w[k] == 0f) continue;
                    var off = X[k] - Ball;
                    float dist = off.magnitude;
                    if (dist < R && dist > 1e-6f)
                    {
                        var push = off * (R / dist - 1f);
                        X[k] += push;
                        Pull -= push / (w[k] * h2);
                        dist = R;
                    }
                    if (Spent[k] && dist > R + 2f * Spacing) Spent[k] = false;
                    if (!Bonded[k] && !Spent[k] && dist < R + skin && dist > 1e-6f)
                    {
                        Bonded[k] = true;
                        // Where it touched, so a new bond starts unloaded
                        Anchor[k] = off;
                        Age[k] = 0f;
                    }
                    if (!Bonded[k]) continue;

                    // A bond is a constraint of zero length to its spot on the ball, which does not give way
                    var spot = Ball + Anchor[k];
                    var g = X[k] - spot;
                    float gl = g.magnitude;
                    float lambda = gl > 1e-7f ? -gl / (w[k] + glue) : 0f;
                    if (gl > 1e-7f) X[k] += g / gl * (w[k] * lambda);
                    Age[k] += h;
                    float force = -lambda / h2;
                    // Only pulling away from the ball opens the glue. Pulled along it, the bond creeps to where the point is
                    var normal = Anchor[k].normalized;
                    float tension = gl > 1e-7f ? force * Mathf.Max(0f, Vector3.Dot(g / gl, normal)) : 0f, shear = Mathf.Sqrt(Mathf.Max(0f, force * force - tension * tension));
                    float strength = Strength(Age[k]);
                    if (shear > strength)
                    {
                        var now = X[k] - Ball;
                        if (now.sqrMagnitude > 1e-12f) Anchor[k] = Vector3.RotateTowards(Anchor[k], now, 0.5f * (shear - strength) / strength * Spacing / R, 0f);
                    }
                    Force[k] = tension;
                    bool fails = s.Rule == BreakRule.Force ? tension > strength : (X[k] - Rest[k]).magnitude > s.StretchLimit;
                    if (fails)
                    {
                        Bonded[k] = false;
                        Spent[k] = true;
                        Force[k] = 0f;
                        Flash[k] = 0.35f;
                        Breaks++;
                        var axis = X[k] - Ball;
                        Broken.Add((k, Time + step * h, new Vector2(axis.x, axis.y).magnitude));
                        continue;
                    }
                    Bonds++;
                    if (gl > 1e-7f) Pull += g / gl * force;
                }

                for (int k = 0; k < X.Length; k++)
                    if (w[k] != 0f) Velocity[k] = (X[k] - previous[k]) / h;
            }
            Time += dt;

            Array.Clear(Strain, 0, Strain.Length);
            for (int c = 0; c < la.Length; c++)
            {
                if (compliance[c] > 1f) continue;
                float e = (X[la[c]] - X[lb[c]]).magnitude / length[c] - 1f;
                Strain[la[c]] = Mathf.Max(Strain[la[c]], e);
                Strain[lb[c]] = Mathf.Max(Strain[lb[c]], e);
            }
        }

        /// <summary> The bonds go, and the ball with them </summary>
        public void Release()
        {
            for (int k = 0; k < Bonded.Length; k++)
                if (Bonded[k])
                {
                    Bonded[k] = false;
                    Spent[k] = true;
                }
        }

        public bool Finite()
        {
            foreach (var x in X)
                if (float.IsNaN(x.x) || float.IsNaN(x.y) || float.IsNaN(x.z) || Mathf.Abs(x.z) > 100f) return false;
            return true;
        }
    }

    public enum Probe { PeelTest, Smear, Free }

    /// <summary>
    ///     Where the ball goes by itself. The peel test presses it into the sheet, waits, and draws it straight back while
    ///     the force is written down; the smear presses and then drags it across
    /// </summary>
    public sealed class Script
    {
        public Probe Probe;
        public float Depth = 0.45f, Hold = 0.6f, PushSpeed = 0.6f, PullSpeed = 0.5f, Start = -1.2f;
        public string Phase { get; private set; } = "";
        public float PhaseTime { get; private set; }
        public int Cycle { get; private set; }
        /// <summary> How far the ball has come back since it started pulling, metres </summary>
        public float Pulled { get; private set; }
        public bool Pulling => Phase == "Pulling";
        int phase;

        public Script(Probe probe) => Probe = probe;

        public void Restart()
        {
            phase = 0;
            PhaseTime = 0f;
            Cycle++;
        }

        public Vector3 Next(Membrane m, float dt)
        {
            float r = m.Settings.Radius, deep = -r + Depth;
            var b = m.Ball;
            PhaseTime += dt;
            Vector3 Toward(Vector3 to, float speed) => Vector3.MoveTowards(b, to, speed * dt);
            switch (Probe)
            {
                case Probe.PeelTest:
                    switch (phase)
                    {
                        case 0:
                            Phase = "Pressing";
                            var p = new Vector3(0f, 0f, deep);
                            if ((b - p).sqrMagnitude < 1e-6f) Go(1);
                            return Toward(p, PushSpeed);
                        case 1:
                            Phase = "Holding";
                            if (PhaseTime >= Hold) Go(2);
                            Pulled = 0f;
                            return b;
                        case 2:
                            Phase = "Pulling";
                            Pulled = deep - b.z;
                            if (b.z <= Start + 0.01f || m.Bonds == 0 && b.z < -r - 0.4f) Go(3);
                            return Toward(new Vector3(0f, 0f, Start), PullSpeed);
                        default:
                            Phase = "Resting";
                            if (PhaseTime > 0.8f) Restart();
                            return b;
                    }
                case Probe.Smear:
                {
                    float side = 0.55f;
                    switch (phase)
                    {
                        case 0:
                            Phase = "Pressing";
                            var p = new Vector3(Cycle % 2 == 0 ? -side : side, 0f, deep);
                            if ((b - p).sqrMagnitude < 1e-6f) Go(1);
                            return Toward(p, PushSpeed);
                        case 1:
                            Phase = "Dragging";
                            var q = new Vector3(side * (Cycle % 2 == 0 ? 1f : -1f), 0.2f * Mathf.Sin(PhaseTime * 3f), deep);
                            if (Mathf.Abs(b.x - q.x) < 1e-3f) Go(2);
                            return Toward(q, 0.35f);
                        default:
                            Phase = "Pulling";
                            if (b.z <= Start + 0.01f) Restart();
                            return Toward(new Vector3(b.x, 0f, Start), PullSpeed);
                    }
                }
                default:
                    Phase = "";
                    return b;
            }
        }

        void Go(int next)
        {
            phase = next;
            PhaseTime = 0f;
        }
    }
}
