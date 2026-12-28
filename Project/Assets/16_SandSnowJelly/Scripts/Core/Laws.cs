// Miguel Rodríguez Gallego
using Unity.Mathematics;

namespace PhysicsSim.Mpm
{
    public enum Matter : byte { Jelly, Snow, Sand, Water, Clay }

    /// <summary> Constants of one material. Only the law changes from one to another </summary>
    public struct Law
    {
        public Matter Kind;
        public float Density, Mu, Lambda;
        /// <summary> Water: bulk modulus and viscosity </summary>
        public float Bulk, Viscosity;
        /// <summary> Snow: how far it stretches before it gives way, how much it hardens when packed </summary>
        public float Squash, Stretch, Hardening, HardestYet;
        /// <summary> Sand: slope of the yield cone, from the friction angle </summary>
        public float Friction;
        /// <summary> Clay: shear stress it holds before it flows </summary>
        public float Yield;

        public static Law Elastic(Matter kind, float density, float young, float poisson) => new Law
        {
            Kind = kind, Density = density,
            Mu = young / (2f * (1f + poisson)),
            Lambda = young * poisson / ((1f + poisson) * (1f - 2f * poisson)),
        };

        public static Law Jelly(float stiffness = 1f) => Elastic(Matter.Jelly, 1f, 320f * stiffness, 0.3f);

        public static Law Snow(float stiffness = 1f, float hardening = 9f)
        {
            var law = Elastic(Matter.Snow, 0.6f, 420f * stiffness, 0.2f);
            law.Squash = 0.042f; law.Stretch = 0.012f; law.Hardening = hardening; law.HardestYet = 2.5f;
            return law;
        }

        public static Law Sand(float stiffness = 1f, float angle = 35f)
        {
            var law = Elastic(Matter.Sand, 1.6f, 700f * stiffness, 0.3f);
            law.Friction = SandSlope(angle);
            return law;
        }

        public static Law Water(float stiffness = 1f) => new Law { Kind = Matter.Water, Density = 1f, Bulk = 700f * stiffness, Viscosity = 0.02f };

        public static Law Clay(float stiffness = 1f)
        {
            var law = Elastic(Matter.Clay, 1.7f, 600f * stiffness, 0.35f);
            law.Yield = 14f * stiffness;
            return law;
        }

        /// <summary> α of Klár et al. 2016 </summary>
        public static float SandSlope(float degrees)
        {
            float s = math.sin(math.radians(degrees));
            return math.sqrt(2f / 3f) * 2f * s / (3f - s);
        }

        /// <summary> Speed of a pressure wave, squared, for a particle hardened by h </summary>
        public float WaveSpeed2(float h = 1f) => Kind == Matter.Water ? Bulk / Density : (Lambda + 2f * Mu) * h / Density;
    }

    /// <summary> 2x2 decompositions and the constitutive laws, callable from Burst </summary>
    public static class MatterMath
    {
        /// <summary> Rotation closest to F </summary>
        public static float2x2 Rotation(in float2x2 f)
        {
            float x = f.c0.x + f.c1.y, y = f.c0.y - f.c1.x;
            float d = math.sqrt(x * x + y * y);
            if (d < 1e-12f) return float2x2.identity;
            float c = x / d, s = y / d;
            return new float2x2(c, -s, s, c);
        }

        /// <summary> F = U diag(σ) Vᵀ with U and V rotations; only the second σ can be negative </summary>
        public static void Svd(in float2x2 f, out float2x2 u, out float2 sigma, out float2x2 v)
        {
            var r = Rotation(f);
            var s = math.mul(math.transpose(r), f);
            float a = s.c0.x, b = 0.5f * (s.c1.x + s.c0.y), d = s.c1.y;
            if (math.abs(b) < 1e-9f) { sigma = new float2(a, d); v = float2x2.identity; }
            else
            {
                float tau = (d - a) / (2f * b);
                float t = (tau >= 0f ? 1f : -1f) / (math.abs(tau) + math.sqrt(1f + tau * tau));
                float c = 1f / math.sqrt(1f + t * t), sn = t * c;
                sigma = new float2(a - t * b, d + t * b);
                v = new float2x2(c, sn, -sn, c);
            }
            u = math.mul(r, v);
        }

        /// <summary> Principal stretches σ of F and the direction of the first one, as (cos 2θ, sin 2θ) </summary>
        struct Stretches
        {
            public float2 Sigma, Axis;
            /// <summary> Flattened or inside out: only the full decomposition is safe </summary>
            public bool Folded;
        }

        /// <summary> From F Fᵀ, without building U and V: the laws are the same in every direction and do not need them </summary>
        static Stretches Principal(in float2x2 f)
        {
            float xx = f.c0.x * f.c0.x + f.c1.x * f.c1.x, yy = f.c0.y * f.c0.y + f.c1.y * f.c1.y;
            float xy = f.c0.x * f.c0.y + f.c1.x * f.c1.y, half = 0.5f * (xx - yy);
            float r = math.sqrt(half * half + xy * xy), first = math.sqrt(0.5f * (xx + yy) + r);
            float second = math.determinant(f) / math.max(first, 1e-12f);
            if (second >= 0.05f)
                return new Stretches { Sigma = new float2(first, second), Axis = r > 1e-12f ? new float2(half, xy) / r : new float2(1f, 0f) };
            Svd(f, out var u, out var s, out _);
            return new Stretches { Sigma = s, Axis = new float2(u.c0.x * u.c0.x - u.c0.y * u.c0.y, 2f * u.c0.x * u.c0.y), Folded = true };
        }

        /// <summary> The symmetric tensor with values a along the principal directions, as (xx, xy, yy) </summary>
        static float3 Spectral(float2 axis, float2 a)
        {
            float mean = 0.5f * (a.x + a.y), half = 0.5f * (a.x - a.y);
            return new float3(mean + half * axis.x, half * axis.y, mean - half * axis.x);
        }

        /// <summary> Changes the principal stretches of F and leaves its directions </summary>
        static void Reshape(ref float2x2 f, in Stretches from, float2 to)
        {
            if (from.Folded)
            {
                Svd(f, out var u, out _, out var v);
                f = Compose(u, to, v);
                return;
            }
            var t = Spectral(from.Axis, to / from.Sigma);
            f = math.mul(new float2x2(t.x, t.y, t.y, t.z), f);
        }

        static float2x2 Compose(in float2x2 u, float2 s, in float2x2 v) => math.mul(new float2x2(u.c0 * s.x, u.c1 * s.y), math.transpose(v));

        /// <summary> Fixed corotated: 2μ(F − R)Fᵀ + λ J (J − 1) I, as (xx, xy, yy) </summary>
        static float3 Corotated(in float2x2 f, float mu, float lambda)
        {
            var d = f - Rotation(f);
            float j = math.determinant(f), l = lambda * j * (j - 1f);
            var p = math.mul(d, math.transpose(f));
            return new float3(2f * mu * p.c0.x + l, mu * (p.c1.x + p.c0.y), 2f * mu * p.c1.y + l);
        }

        public static float Hardness(in Law law, float plastic) => math.clamp(math.exp(law.Hardening * (1f - plastic)), 0.3f, law.HardestYet);

        /// <summary>
        ///     Moves the deformation of a particle on by one step with velocity gradient c, takes away what its material
        ///     cannot hold and returns the Kirchhoff stress. memory: water J, snow Jp, sand volume correction
        /// </summary>
        public static float3 Update(in Law law, in float2x2 c, float dt, ref float2x2 f, ref float memory)
        {
            if (law.Kind == Matter.Water)
            {
                // Only the volume is remembered. Cavitation: a stretched drop stops pulling
                memory = math.clamp(memory * (1f + dt * (c.c0.x + c.c1.y)), 0.6f, 1.05f);
                float p = law.Bulk * (1f - memory);
                if (p < 0f) p *= 0.1f;
                float m = law.Viscosity;
                return new float3(-p * memory + 2f * m * c.c0.x, m * (c.c1.x + c.c0.y), -p * memory + 2f * m * c.c1.y);
            }

            f = math.mul(float2x2.identity + dt * c, f);

            switch (law.Kind)
            {
                case Matter.Jelly:
                    return Corotated(f, law.Mu, law.Lambda);

                case Matter.Snow:
                {
                    // Stomakhin et al. 2013: elastic part clamped, the rest is kept as plastic volume
                    var st = Principal(f);
                    var kept = math.clamp(st.Sigma, 1f - law.Squash, 1f + law.Stretch);
                    if (math.any(kept != st.Sigma))
                    {
                        float trial = st.Sigma.x * st.Sigma.y;
                        memory = math.clamp(memory * trial / (kept.x * kept.y), 0.6f, 4f);
                        Reshape(ref f, st, kept);
                    }
                    float h = Hardness(law, memory), volume = kept.x * kept.y;
                    // Fixed corotated on the principal stretches: 2μσ(σ − 1) + λJ(J − 1)
                    return Spectral(st.Axis, h * (2f * law.Mu * kept * (kept - 1f) + law.Lambda * volume * (volume - 1f)));
                }

                case Matter.Sand:
                {
                    // Drucker-Prager on the log strain (Klár et al. 2016), volume kept after Tampubolon et al. 2017
                    var st = Principal(f);
                    var strain = math.log(math.max(st.Sigma, 0.05f));
                    float before = strain.x + strain.y;
                    var e = strain + 0.5f * memory;
                    float trace = e.x + e.y;
                    var shear = e - 0.5f * trace;
                    float size = math.length(shear);
                    bool open = trace >= 0f;
                    float excess = open ? 0f : size + (law.Lambda + law.Mu) / law.Mu * trace * law.Friction;
                    if (open) strain = 0f;
                    else if (excess > 0f && size > 1e-9f) strain = e - excess / size * shear;
                    if (open || excess > 0f)
                    {
                        memory = math.clamp(memory + before - strain.x - strain.y, -0.5f, 0.5f);
                        Reshape(ref f, st, math.exp(strain));
                    }
                    float tr = strain.x + strain.y;
                    return Spectral(st.Axis, 2f * law.Mu * strain + law.Lambda * tr);
                }

                default:
                {
                    // Clay: von Mises on the log strain, so it keeps the shape it is pressed into
                    var st = Principal(f);
                    var strain = math.log(math.max(st.Sigma, 0.05f));
                    float trace = strain.x + strain.y;
                    var shear = strain - 0.5f * trace;
                    float stress = 2f * law.Mu * math.length(shear);
                    if (stress > law.Yield)
                    {
                        strain = 0.5f * trace + shear * (law.Yield / stress);
                        Reshape(ref f, st, math.exp(strain));
                    }
                    return Spectral(st.Axis, 2f * law.Mu * strain + law.Lambda * trace);
                }
            }
        }
    }
}
