// Miguel Rodríguez Gallego
using System;
using UnityEngine;

namespace PhysicsSim.Afloat
{
    /// <summary>
    ///     The small waves and the foam that boats leave: a height field that follows them around. It is drawn on top of
    ///     the sea and does not push anything
    /// </summary>
    public sealed class Wake
    {
        public readonly int Size;
        public readonly float Cell;
        public float[] Height, Foam;
        float[] before, pressed, pressing;
        public int CornerX, CornerZ;

        public Wake(int size = 128, float cell = 0.55f)
        {
            Size = size; Cell = cell;
            Height = new float[size * size]; before = new float[size * size]; Foam = new float[size * size]; pressed = new float[size * size]; pressing = new float[size * size];
        }

        public void Clear() { Array.Clear(Height, 0, Height.Length); Array.Clear(before, 0, before.Length); Array.Clear(Foam, 0, Foam.Length); Array.Clear(pressed, 0, pressed.Length); Array.Clear(pressing, 0, pressing.Length); }

        /// <summary> Keeps (x, z) near the middle, moving what there is by whole cells </summary>
        public void Follow(float x, float z)
        {
            int cx = Mathf.FloorToInt(x / Cell) - Size / 2, cz = Mathf.FloorToInt(z / Cell) - Size / 2;
            int dx = cx - CornerX, dz = cz - CornerZ;
            if (Mathf.Abs(dx) < 8 && Mathf.Abs(dz) < 8) return;
            foreach (var field in new[] { Height, before, Foam, pressed })
            {
                var old = (float[])field.Clone();
                for (int j = 0; j < Size; j++)
                    for (int i = 0; i < Size; i++)
                    {
                        int a = i + dx, b = j + dz;
                        field[j * Size + i] = a >= 0 && b >= 0 && a < Size && b < Size ? old[b * Size + a] : 0f;
                    }
            }
            CornerX = cx; CornerZ = cz;
        }

        void Disc(float[] field, float x, float z, float radius, float amount, bool most)
        {
            float fx = x / Cell - CornerX, fz = z / Cell - CornerZ, r = radius / Cell;
            for (int j = Mathf.Max(1, (int)(fz - r)); j <= Mathf.Min(Size - 2, (int)(fz + r) + 1); j++)
                for (int i = Mathf.Max(1, (int)(fx - r)); i <= Mathf.Min(Size - 2, (int)(fx + r) + 1); i++)
                {
                    float d = ((i - fx) * (i - fx) + (j - fz) * (j - fz)) / (r * r);
                    if (d >= 1f) continue;
                    int k = j * Size + i; float v = amount * (1f - d);
                    field[k] = most ? Mathf.Max(field[k], v) : field[k] + v;
                }
        }

        /// <summary> Where a boat presses the water this step, and the foam it churns up </summary>
        public void Press(Body b)
        {
            if (!b.Shaped || b.Displacement <= 0f) return;
            var lines = b.Lines;
            float speed = new Vector2(b.Velocity.x, b.Velocity.z).magnitude, down = Mathf.Abs(b.Velocity.y);
            float deep = Mathf.Min(0.35f, 0.07f * lines.Beam);
            for (int i = 0; i < 9; i++)
            {
                float s = -0.9f + 0.225f * i, half = lines.Half(s);
                Vector3 at = b.ToWorld(new Vector3(0f, 0.3f, s * lines.Length / 2f));
                Disc(pressing, at.x, at.z, Mathf.Max(Cell * 1.5f, half), deep, true);
            }
            if (speed > 0.6f)
            {
                float much = Mathf.Clamp01((speed - 0.6f) * 0.3f);
                Vector3 stern = b.ToWorld(new Vector3(0f, 0.3f, -lines.Length * 0.52f)), bow = b.ToWorld(new Vector3(0f, 0.3f, lines.Length * 0.46f));
                Disc(Foam, stern.x, stern.z, lines.Beam * 0.34f, much, true);
                Disc(Foam, bow.x, bow.z, lines.Beam * 0.25f, much * 0.7f, true);
            }
            if (down > 0.5f) Disc(Foam, b.Position.x, b.Position.z, lines.Beam * 0.7f, Mathf.Clamp01(down - 0.5f), true);
        }

        /// <summary> One step of the wave equation; what presses harder or lighter than before makes waves </summary>
        public void Step(float dt, float speed = 2.6f)
        {
            float k = Mathf.Min(0.45f, speed * speed * dt * dt / (Cell * Cell)), keep = 1f - 0.5f * dt, fade = Mathf.Exp(-dt / 5f);
            for (int j = 1; j < Size - 1; j++)
                for (int i = 1; i < Size - 1; i++)
                {
                    int at = j * Size + i;
                    float h = Height[at];
                    before[at] = h + (h - before[at]) * keep + k * (Height[at - 1] + Height[at + 1] + Height[at - Size] + Height[at + Size] - 4f * h);
                }
            (Height, before) = (before, Height);
            for (int at = 0; at < pressed.Length; at++)
            {
                float change = pressing[at] - pressed[at];
                if (change != 0f) Height[at] -= change * 0.5f;
                pressed[at] = pressing[at]; pressing[at] = 0f;
                Height[at] *= 0.997f;
                Foam[at] *= fade;
            }
        }
    }
}
