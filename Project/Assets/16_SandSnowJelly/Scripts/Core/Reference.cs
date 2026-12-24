// Miguel Rodríguez Gallego
using System;
using Unity.Mathematics;

namespace PhysicsSim.Mpm
{
    /// <summary>
    ///     One step of the same method written out in plain C# and double precision, with its own decompositions and no
    ///     walls or solids. The tests hold the Burst jobs against it
    /// </summary>
    public static class Reference
    {
        public static void Step(Particle[] particles, Mpm sim, double dt)
        {
            var layout = sim.Layout;
            int w = layout.Width, h = layout.Height, pad = Layout.Pad;
            double dx = layout.Dx, k = 4.0 / (dx * dx);
            var mass = new double[w, h];
            var vx = new double[w, h];
            var vy = new double[w, h];

            foreach (var p in particles)
            {
                Stencil(p.X, dx, pad, out int i0, out int j0, out double fx, out double fy, out var wx, out var wy);
                double s = -dt * p.Volume * k;
                double axx = s * p.Stress.x + p.Mass * p.C.c0.x, axy = s * p.Stress.y + p.Mass * p.C.c1.x;
                double ayx = s * p.Stress.y + p.Mass * p.C.c0.y, ayy = s * p.Stress.z + p.Mass * p.C.c1.y;
                for (int a = 0; a < 3; a++)
                for (int b = 0; b < 3; b++)
                {
                    double weight = wx[a] * wy[b], rx = (a - fx) * dx, ry = (b - fy) * dx;
                    mass[i0 + a, j0 + b] += weight * p.Mass;
                    vx[i0 + a, j0 + b] += weight * (p.Mass * p.V.x + axx * rx + axy * ry);
                    vy[i0 + a, j0 + b] += weight * (p.Mass * p.V.y + ayx * rx + ayy * ry);
                }
            }

            for (int i = 0; i < w; i++)
            for (int j = 0; j < h; j++)
            {
                if (mass[i, j] <= 0) continue;
                double x = (i - pad) * dx, y = (j - pad) * dx;
                double u = vx[i, j] / mass[i, j] + sim.Gravity.x * dt, v = vy[i, j] / mass[i, j] + sim.Gravity.y * dt;
                if (x <= 0 && u < 0) Stop(ref u, ref v, sim.BoxFriction * 0.3);
                if (x >= layout.Size.x && u > 0) Stop(ref u, ref v, sim.BoxFriction * 0.3);
                if (y <= 0 && v < 0) Stop(ref v, ref u, sim.BoxFriction);
                if (y >= layout.Size.y && v > 0) Stop(ref v, ref u, 0);
                vx[i, j] = u;
                vy[i, j] = v;
            }

            for (int n = 0; n < particles.Length; n++)
            {
                var p = particles[n];
                Stencil(p.X, dx, pad, out int i0, out int j0, out double fx, out double fy, out var wx, out var wy);
                double u = 0, v = 0, c00 = 0, c01 = 0, c10 = 0, c11 = 0;
                for (int a = 0; a < 3; a++)
                for (int b = 0; b < 3; b++)
                {
                    double weight = wx[a] * wy[b], rx = (a - fx) * dx, ry = (b - fy) * dx;
                    double gx = weight * vx[i0 + a, j0 + b], gy = weight * vy[i0 + a, j0 + b];
                    u += gx; v += gy;
                    c00 += k * gx * rx; c01 += k * gx * ry; c10 += k * gy * rx; c11 += k * gy * ry;
                }
                p.V = new float2((float)u, (float)v);
                var moved = p.X + (float)dt * p.V;
                p.X = math.clamp(moved, 0.25f * layout.Dx, layout.Size - 0.25f * layout.Dx);
                p.C = new float2x2((float)c00, (float)c01, (float)c10, (float)c11);
                Constitute(ref p, sim.LawOf(p.Matter), dt, c00, c01, c10, c11);
                particles[n] = p;
            }
        }

        static void Stop(ref double into, ref double along, double friction)
        {
            double loss = friction * Math.Abs(into);
            along = Math.Abs(along) <= loss ? 0 : along - Math.Sign(along) * loss;
            into = 0;
        }

        static void Stencil(float2 x, double dx, int pad, out int i, out int j, out double fx, out double fy, out double[] wx, out double[] wy)
        {
            double gx = x.x / dx + pad, gy = x.y / dx + pad;
            i = (int)(gx - 0.5);
            j = (int)(gy - 0.5);
            fx = gx - i;
            fy = gy - j;
            wx = new[] { 0.5 * (1.5 - fx) * (1.5 - fx), 0.75 - (fx - 1) * (fx - 1), 0.5 * (fx - 0.5) * (fx - 0.5) };
            wy = new[] { 0.5 * (1.5 - fy) * (1.5 - fy), 0.75 - (fy - 1) * (fy - 1), 0.5 * (fy - 0.5) * (fy - 0.5) };
        }

        static void Constitute(ref Particle p, in Law law, double dt, double c00, double c01, double c10, double c11)
        {
            if (law.Kind == Matter.Water)
            {
                double j = Math.Min(1.05, Math.Max(0.6, p.Memory * (1 + dt * (c00 + c11))));
                double pressure = law.Bulk * (1 - j);
                if (pressure < 0) pressure *= 0.1;
                p.Memory = (float)j;
                p.Stress = new float3((float)(-pressure * j + 2 * law.Viscosity * c00), (float)(law.Viscosity * (c01 + c10)), (float)(-pressure * j + 2 * law.Viscosity * c11));
                return;
            }

            double f00 = (1 + dt * c00) * p.F.c0.x + dt * c01 * p.F.c0.y, f01 = (1 + dt * c00) * p.F.c1.x + dt * c01 * p.F.c1.y;
            double f10 = dt * c10 * p.F.c0.x + (1 + dt * c11) * p.F.c0.y, f11 = dt * c10 * p.F.c1.x + (1 + dt * c11) * p.F.c1.y;

            // Principal stretches and axes from F Fᵀ
            double a = f00 * f00 + f01 * f01, b = f00 * f10 + f01 * f11, d = f10 * f10 + f11 * f11;
            double angle = 0.5 * Math.Atan2(2 * b, a - d), cos = Math.Cos(angle), sin = Math.Sin(angle);
            double s1 = Math.Sqrt(a * cos * cos + 2 * b * cos * sin + d * sin * sin);
            double s2 = Math.Sqrt(a * sin * sin - 2 * b * cos * sin + d * cos * cos);
            double t1, t2, n00 = f00, n01 = f01, n10 = f10, n11 = f11;

            if (law.Kind == Matter.Jelly)
            {
                // Without inversion the corotated stress has the same axes: 2μ σ(σ − 1) + λ J(J − 1)
                double j = f00 * f11 - f01 * f10, volume = law.Lambda * j * (j - 1);
                t1 = 2 * law.Mu * s1 * (s1 - 1) + volume;
                t2 = 2 * law.Mu * s2 * (s2 - 1) + volume;
            }
            else
            {
                double e1 = Math.Log(s1) + 0.5 * p.Memory, e2 = Math.Log(s2) + 0.5 * p.Memory, trace = e1 + e2;
                double h1 = e1 - 0.5 * trace, h2 = e2 - 0.5 * trace, size = Math.Sqrt(h1 * h1 + h2 * h2);
                double n1 = Math.Log(s1), n2 = Math.Log(s2);
                double excess = trace >= 0 ? 0 : size + (law.Lambda + law.Mu) / law.Mu * trace * law.Friction;
                bool changed = false;
                if (trace >= 0) { n1 = n2 = 0; changed = true; }
                else if (excess > 0 && size > 1e-9) { n1 = e1 - excess / size * h1; n2 = e2 - excess / size * h2; changed = true; }
                if (changed)
                {
                    p.Memory = (float)Math.Min(0.5, Math.Max(-0.5, p.Memory + Math.Log(s1) + Math.Log(s2) - n1 - n2));
                    // New F = Q diag(σ'/σ) Qᵀ F
                    double r1 = Math.Exp(n1) / s1, r2 = Math.Exp(n2) / s2;
                    double m00 = r1 * cos * cos + r2 * sin * sin, m01 = (r1 - r2) * cos * sin, m11 = r1 * sin * sin + r2 * cos * cos;
                    n00 = m00 * f00 + m01 * f10; n01 = m00 * f01 + m01 * f11;
                    n10 = m01 * f00 + m11 * f10; n11 = m01 * f01 + m11 * f11;
                }
                t1 = 2 * law.Mu * n1 + law.Lambda * (n1 + n2);
                t2 = 2 * law.Mu * n2 + law.Lambda * (n1 + n2);
            }
            p.F = new float2x2((float)n00, (float)n01, (float)n10, (float)n11);
            p.Stress = new float3((float)(t1 * cos * cos + t2 * sin * sin), (float)((t1 - t2) * cos * sin), (float)(t1 * sin * sin + t2 * cos * cos));
        }
    }
}
