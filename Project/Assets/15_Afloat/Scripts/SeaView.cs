// Miguel Rodríguez Gallego
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace PhysicsSim.Afloat
{
    /// <summary> The sea and the sky on screen: a mesh that is finer near the middle, the waves as numbers and the wake as a picture </summary>
    public sealed class SeaView
    {
        const int Waves = 12, Hulls = 8;

        readonly Material water, dome;
        readonly Mesh disc, sphere;
        readonly Texture2D picture;
        readonly ushort[] texels;
        readonly Vector4[] a = new Vector4[Waves], b = new Vector4[Waves], ha = new Vector4[Hulls], hb = new Vector4[Hulls], hc = new Vector4[Hulls];
        readonly Matrix4x4[] hm = new Matrix4x4[Hulls];

        public SeaView(Wake wake)
        {
            water = new Material(Shader.Find("Hidden/PhysicsSim/AfloatSea")) { hideFlags = HideFlags.HideAndDontSave };
            dome = new Material(Shader.Find("Hidden/PhysicsSim/AfloatSky")) { hideFlags = HideFlags.HideAndDontSave };
            disc = Disc(); sphere = Ball();
            picture = new Texture2D(wake.Size, wake.Size, TextureFormat.RGHalf, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            texels = new ushort[wake.Size * wake.Size * 2];
        }

        public void Destroy() { Object.Destroy(water); Object.Destroy(dome); Object.Destroy(disc); Object.Destroy(sphere); Object.Destroy(picture); }

        static Mesh Disc()
        {
            const int around = 220;
            var radii = new List<float> { 0f };
            for (float r = 0.35f; r < 900f; r += Mathf.Max(0.35f, r * 0.042f)) radii.Add(r);
            var v = new Vector3[radii.Count * around]; var t = new List<int>();
            for (int j = 0; j < radii.Count; j++)
                for (int i = 0; i < around; i++)
                {
                    float turn = (i + (j % 2) * 0.5f) * Mathf.PI * 2f / around;
                    v[j * around + i] = new Vector3(Mathf.Sin(turn) * radii[j], 0f, Mathf.Cos(turn) * radii[j]);
                }
            for (int j = 0; j + 1 < radii.Count; j++)
                for (int i = 0; i < around; i++)
                {
                    int p = j * around + i, q = j * around + (i + 1) % around, r = p + around, s = q + around;
                    t.Add(p); t.Add(r); t.Add(q); t.Add(q); t.Add(r); t.Add(s);
                }
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = v; mesh.SetTriangles(t, 0); mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 5000f);
            return mesh;
        }

        static Mesh Ball()
        {
            var ball = Solid.Ball(1f, 24, 16);
            var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, vertices = ball.Points, triangles = ball.Triangles };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 5000f);
            return mesh;
        }

        public void Draw(Camera cam, Sea sea, Wake wake, IReadOnlyList<Body> bodies, Vector3 centre, float wind, float windFrom, float overcast, float clear, Vector4 isle, float clock)
        {
            Shader.SetGlobalFloat("_Overcast", overcast); Shader.SetGlobalFloat("_Clock", clock);
            for (int i = 0; i < Waves; i++)
            {
                if (i < sea.Waves.Count) { var w = sea.Waves[i]; a[i] = new Vector4(w.Dx, w.Dz, w.K, w.Amp); b[i] = new Vector4(w.Omega, w.Phase, w.Pinch, 0f); }
                else a[i] = b[i] = Vector4.zero;
            }
            int hulls = 0;
            foreach (var body in bodies)
            {
                if (!body.Shaped || hulls >= Hulls) continue;
                var l = body.Lines;
                hm[hulls] = Matrix4x4.TRS(body.Origin, body.Turn, Vector3.one).inverse;
                ha[hulls] = new Vector4(l.Length, l.Beam, l.Depth, l.Stern);
                hb[hulls] = new Vector4(l.BowPower, l.SternPower, l.Round, l.Sheer);
                hc[hulls] = new Vector4(l.Rocker, body.Hull.Low.y, new Vector2(body.Velocity.x, body.Velocity.z).magnitude, 0f);
                hulls++;
            }
            for (int i = 0; i < wake.Height.Length; i++) { texels[i * 2] = Mathf.FloatToHalf(wake.Height[i]); texels[i * 2 + 1] = Mathf.FloatToHalf(wake.Foam[i]); }
            picture.SetPixelData(texels, 0); picture.Apply(false);

            water.SetVectorArray("_WaveA", a); water.SetVectorArray("_WaveB", b);
            water.SetMatrixArray("_HullM", hm); water.SetVectorArray("_HullA", ha); water.SetVectorArray("_HullB", hb); water.SetVectorArray("_HullC", hc);
            water.SetFloat("_Hulls", hulls); water.SetFloat("_SeaTime", sea.Time); water.SetFloat("_Clear", clear); water.SetFloat("_Wind", wind);
            water.SetVector("_Wind2", new Vector4(Mathf.Sin(windFrom), Mathf.Cos(windFrom)));
            water.SetVector("_Centre", new Vector4(Mathf.Round(centre.x), 0f, Mathf.Round(centre.z)));
            water.SetVector("_Isle", isle);
            float side = wake.Size * wake.Cell;
            water.SetVector("_WakeBox", new Vector4(wake.CornerX * wake.Cell - wake.Cell * 0.5f, wake.CornerZ * wake.Cell - wake.Cell * 0.5f, 1f / side));
            water.SetTexture("_Wake", picture);
            Graphics.DrawMesh(disc, Matrix4x4.identity, water, 0, null, 0, null, ShadowCastingMode.Off, false);
            Graphics.DrawMesh(sphere, Matrix4x4.TRS(cam.transform.position, Quaternion.identity, Vector3.one * 600f), dome, 0, null, 0, null, ShadowCastingMode.Off, false);
        }
    }
}
