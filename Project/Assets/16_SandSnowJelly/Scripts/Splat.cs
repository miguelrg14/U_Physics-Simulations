// Miguel Rodríguez Gallego
using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace PhysicsSim.Mpm
{
    /// <summary>
    ///     The particles spread on a small picture: for each texel how much of each material there is and its colour.
    ///     The shader turns those fields into bodies with an edge, a surface and a shadow
    /// </summary>
    public sealed class Splat : IDisposable
    {
        public const int Size = 256;

        NativeArray<float4> dyes, kinds;
        NativeArray<float> clays, depth;
        NativeArray<float3> palette;
        NativeArray<Color32> colour, cover, extra;
        public readonly Texture2D Colour, Cover, Extra, Walls;
        NativeArray<byte> wallPixels;
        int wallVersion = -1;

        static Texture2D Make(int w, int h, TextureFormat format, string name) =>
            new Texture2D(w, h, format, false, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };

        public Splat(Layout layout, Color32[] colours)
        {
            dyes = new NativeArray<float4>(Size * Size, Allocator.Persistent);
            kinds = new NativeArray<float4>(Size * Size, Allocator.Persistent);
            clays = new NativeArray<float>(Size * Size, Allocator.Persistent);
            palette = new NativeArray<float3>(colours.Length, Allocator.Persistent);
            for (int i = 0; i < colours.Length; i++) palette[i] = new float3(colours[i].r, colours[i].g, colours[i].b);
            colour = new NativeArray<Color32>(Size * Size, Allocator.Persistent);
            cover = new NativeArray<Color32>(Size * Size, Allocator.Persistent);
            extra = new NativeArray<Color32>(Size * Size, Allocator.Persistent);
            depth = new NativeArray<float>(Size * Size, Allocator.Persistent);
            wallPixels = new NativeArray<byte>(layout.Width * layout.Height, Allocator.Persistent);
            Colour = Make(Size, Size, TextureFormat.RGBA32, "Matter colour");
            Cover = Make(Size, Size, TextureFormat.RGBA32, "Matter cover");
            Extra = Make(Size, Size, TextureFormat.RGBA32, "Matter extra");
            Walls = Make(layout.Width, layout.Height, TextureFormat.R8, "Matter walls");
        }

        public void Dispose()
        {
            if (!dyes.IsCreated) return;
            dyes.Dispose(); kinds.Dispose(); clays.Dispose(); depth.Dispose(); palette.Dispose(); colour.Dispose(); cover.Dispose(); extra.Dispose(); wallPixels.Dispose();
            foreach (var t in new[] { Colour, Cover, Extra, Walls })
                if (Application.isPlaying) UnityEngine.Object.Destroy(t);
                else UnityEngine.Object.DestroyImmediate(t);
        }

        public void Draw(Mpm sim)
        {
            new SplatJob
            {
                Particles = sim.Particles, Count = sim.Count, Dyes = dyes, Kinds = kinds, Clays = clays, Depth = depth, Palette = palette, Colour = colour, Cover = cover, Extra = extra,
                TexelsPerUnit = Size / sim.Layout.Size.x, Spacing = sim.Spacing,
            }.Run();
            Colour.SetPixelData(colour, 0); Colour.Apply(false);
            Cover.SetPixelData(cover, 0); Cover.Apply(false);
            Extra.SetPixelData(extra, 0); Extra.Apply(false);
            if (wallVersion == sim.WallVersion) return;
            wallVersion = sim.WallVersion;
            var walls = sim.Walls;
            // Half grey is the face of the wall; one dx to either side reaches black and white
            for (int i = 0; i < walls.Length; i++) wallPixels[i] = (byte)math.round(255f * math.saturate(0.5f - walls[i] / (2f * sim.Layout.Dx)));
            Walls.SetPixelData(wallPixels, 0); Walls.Apply(false);
        }

        [BurstCompile(CompileSynchronously = true)]
        struct SplatJob : IJob
        {
            [ReadOnly] public NativeArray<Particle> Particles;
            [ReadOnly] public NativeArray<float3> Palette;
            /// <summary> Per texel: colour and wear; jelly, snow, sand and water; clay </summary>
            public NativeArray<float4> Dyes, Kinds;
            public NativeArray<float> Clays, Depth;
            public NativeArray<Color32> Colour, Cover, Extra;
            public int Count;
            public float TexelsPerUnit, Spacing;

            public unsafe void Execute()
            {
                for (int i = 0; i < Dyes.Length; i++) { Dyes[i] = 0f; Kinds[i] = 0f; Clays[i] = 0f; }
                // Wide enough that packed particles give an even field
                float radius = Spacing * 2f * TexelsPerUnit, r2 = radius * radius;
                float full = 0f, gap = Spacing * TexelsPerUnit;
                for (int j = -3; j <= 3; j++)
                for (int i = -3; i <= 3; i++)
                {
                    float q = 1f - (i * i + j * j) * gap * gap / r2;
                    if (q > 0f) full += q * q;
                }

                for (int n = 0; n < Count; n++)
                {
                    var p = Particles[n];
                    var c = p.X * TexelsPerUnit - 0.5f;
                    var rgb = Palette[p.Tint];
                    float speed = math.length(p.V);
                    // How packed or worn: compacted snow, stretched water
                    float worn = p.Matter == Matter.Snow ? math.saturate((1f - p.Memory) * 4f)
                        : p.Matter == Matter.Water ? math.saturate((speed - 2.5f) / 6f + (p.Memory - 1f) * 8f)
                        : 0f;
                    int x0 = math.max(0, (int)math.ceil(c.x - radius)), x1 = math.min(Size - 1, (int)(c.x + radius));
                    int y0 = math.max(0, (int)math.ceil(c.y - radius)), y1 = math.min(Size - 1, (int)(c.y + radius));
                    var dye = new float4(rgb, worn);
                    var kind = new float4(p.Matter == Matter.Jelly ? 1f : 0f, p.Matter == Matter.Snow ? 1f : 0f, p.Matter == Matter.Sand ? 1f : 0f, p.Matter == Matter.Water ? 1f : 0f);
                    float clayness = p.Matter == Matter.Clay ? 1f : 0f;
                    for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x - c.x, dy = y - c.y, q = 1f - (dx * dx + dy * dy) / r2;
                        if (q <= 0f) continue;
                        float w = q * q;
                        int at = y * Size + x;
                        Dyes[at] += w * dye;
                        Kinds[at] += w * kind;
                        Clays[at] += w * clayness;
                    }
                }

                // Half of this reaches 255, so there is room above a full body
                float scale = 170f / full;
                for (int t = 0; t < Size * Size; t++)
                {
                    var kind = Kinds[t];
                    var dye = Dyes[t];
                    float clay = Clays[t], total = math.csum(kind) + clay;
                    if (total <= 0f)
                    {
                        Colour[t] = default; Cover[t] = default; Extra[t] = default;
                        continue;
                    }
                    float inv = 1f / total;
                    Colour[t] = new Color32(Byte(dye.x * inv), Byte(dye.y * inv), Byte(dye.z * inv), Byte(total * scale));
                    Cover[t] = new Color32(Byte(kind.x * scale), Byte(kind.y * scale), Byte(kind.z * scale), Byte(kind.w * scale));
                    Extra[t] = new Color32(Byte(clay * scale), Byte(dye.w * inv * 255f), 0, 0);
                }
                Deepen();
            }

            /// <summary> How far under its surface each point of the water is, smoothed sideways, into the blue of the extra picture </summary>
            void Deepen()
            {
                for (int x = 0; x < Size; x++)
                {
                    float under = 0f;
                    for (int y = Size - 1; y >= 0; y--)
                    {
                        under = Cover[y * Size + x].a > 60 ? under + 1f : 0f;
                        Depth[y * Size + x] = under;
                    }
                }
                const int Reach = 5;
                for (int y = 0; y < Size; y++)
                {
                    int row = y * Size;
                    float sum = 0f;
                    for (int x = -Reach; x <= Reach; x++) sum += Depth[row + math.clamp(x, 0, Size - 1)];
                    for (int x = 0; x < Size; x++)
                    {
                        var c = Extra[row + x];
                        // Full blue some two units down
                        c.b = Byte(sum / (2 * Reach + 1) * 5f);
                        Extra[row + x] = c;
                        sum += Depth[row + math.min(x + Reach + 1, Size - 1)] - Depth[row + math.max(x - Reach, 0)];
                    }
                }
            }

            static byte Byte(float v) => (byte)math.min(255f, v + 0.5f);
        }
    }
}
