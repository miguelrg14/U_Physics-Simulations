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

        /// <summary> U diag(a) Uᵀ as (xx, xy, yy) </summary>
        static float3 Spectral(in float2x2 u, float2 a) => new float3(
            u.c0.x * u.c0.x * a.x + u.c1.x * u.c1.x * a.y,
            u.c0.x * u.c0.y * a.x + u.c1.x * u.c1.y * a.y,
            u.c0.y * u.c0.y * a.x + u.c1.y * u.c1.y * a.y);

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
                    Svd(f, out var u, out var s, out var v);
                    var kept = math.clamp(s, 1f - law.Squash, 1f + law.Stretch);
                    if (math.any(kept != s))
                    {
                        float trial = s.x * s.y;
                        memory = math.clamp(memory * trial / (kept.x * kept.y), 0.6f, 4f);
                        f = Compose(u, kept, v);
                    }
                    float h = Hardness(law, memory);
                    return Corotated(f, law.Mu * h, law.Lambda * h);
                }

                case Matter.Sand:
                {
                    // Drucker-Prager on the log strain (Klár et al. 2016), volume kept after Tampubolon et al. 2017
                    Svd(f, out var u, out var s, out var v);
                    s = math.max(s, 0.05f);
                    var strain = math.log(s);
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
                        f = Compose(u, math.exp(strain), v);
                    }
                    float tr = strain.x + strain.y;
                    return Spectral(u, 2f * law.Mu * strain + law.Lambda * tr);
                }

                default:
                {
                    // Clay: von Mises on the log strain, so it keeps the shape it is pressed into
                    Svd(f, out var u, out var s, out var v);
                    s = math.max(s, 0.05f);
                    var strain = math.log(s);
                    float trace = strain.x + strain.y;
                    var shear = strain - 0.5f * trace;
                    float stress = 2f * law.Mu * math.length(shear);
                    if (stress > law.Yield)
                    {
                        strain = 0.5f * trace + shear * (law.Yield / stress);
                        f = Compose(u, math.exp(strain), v);
                    }
                    return Spectral(u, 2f * law.Mu * strain + law.Lambda * trace);
                }
            }
        }
    }
}
