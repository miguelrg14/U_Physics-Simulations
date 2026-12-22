// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace PhysicsSim.Collision3D.Tests
{
    public class Collision3DTests
    {
        static int Edges(Shape s)
        {
            int n = 0;
            foreach (var f in s.Faces) n += f.Length;
            return n / 2;
        }

        static Shape Solid(System.Random random)
        {
            Shape s;
            do s = Solids.Any(random, 1f); while (s.Radius > 0f);
            return s;
        }

        static (Placed, Placed) Two(System.Random random)
        {
            Vector3 at = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * 3.4f;
            return (new Placed { Shape = Solid(random), Rotation = Solids.AnyTurn(random) }, new Placed { Shape = Solid(random), Rotation = Solids.AnyTurn(random), Position = at });
        }

        static float Gap(Placed a, Placed b, Vector3 n)
        {
            float ma = float.MinValue, mb = float.MaxValue;
            for (int i = 0; i < a.Shape.Points.Length; i++) ma = Mathf.Max(ma, Vector3.Dot(n, a.Point(i)));
            for (int i = 0; i < b.Shape.Points.Length; i++) mb = Mathf.Min(mb, Vector3.Dot(n, b.Point(i)));
            return mb - ma;
        }

        /// <summary> The separating axis test with every face and every pair of edges: slow and exact </summary>
        static float BruteForce(Placed a, Placed b)
        {
            float best = float.MinValue;
            foreach (var n in a.Shape.Normals) best = Mathf.Max(best, Gap(a, b, a.Rotation * n));
            foreach (var n in b.Shape.Normals) best = Mathf.Max(best, Gap(a, b, -(b.Rotation * n)));
            List<Vector3> Sides(Placed p)
            {
                var list = new List<Vector3>();
                foreach (var f in p.Shape.Faces)
                    for (int i = 0; i < f.Length; i++)
                        if (f[i] < f[(i + 1) % f.Length]) list.Add((p.Rotation * (p.Shape.Points[f[(i + 1) % f.Length]] - p.Shape.Points[f[i]])).normalized);
                return list;
            }
            var other = Sides(b);
            foreach (var e in Sides(a))
                foreach (var f in other)
                {
                    var n = Vector3.Cross(e, f);
                    if (n.sqrMagnitude < 1e-6f) continue;
                    n = n.normalized;
                    best = Mathf.Max(best, Mathf.Max(Gap(a, b, n), Gap(a, b, -n)));
                }
            return best;
        }

        [Test] public void RegularSolidsHaveTheirFacesVolumeAndInertia()
        {
            var box = Shape.Box(new Vector3(1f, 2f, 3f));
            Assert.AreEqual(6, box.Faces.Length); Assert.AreEqual(8, box.Points.Length); Assert.AreEqual(12, Edges(box));
            Assert.AreEqual(6f, box.Volume, 1e-4f);
            Assert.AreEqual(6.5f + 5f + 2.5f, box.Inertia.x + box.Inertia.y + box.Inertia.z, 1e-3f);
            Assert.AreEqual(12, Solids.Dodecahedron(1f).Faces.Length, "its triangles have to become pentagons");
            Assert.AreEqual(20, Solids.Icosahedron(1f).Faces.Length);
            Assert.AreEqual(2.7852f, Solids.Dodecahedron(1f).Volume, 1e-3f);
            Assert.AreEqual(8f / 3f, Solids.Tetrahedron(1f).Volume, 1e-4f);
        }

        [Test] public void EveryHullHoldsItsPointsAndIsClosed()
        {
            var random = new System.Random(5);
            for (int i = 0; i < 200; i++)
            {
                var s = Solids.Rock(random, 1f, 6 + i % 30);
                Assert.AreEqual(2, s.Points.Length - Edges(s) + s.Faces.Length, "Euler");
                for (int f = 0; f < s.Faces.Length; f++)
                    foreach (var p in s.Points) Assert.Less(Vector3.Dot(s.Normals[f], p - s.Points[s.Faces[f][0]]), 1e-3f);
                Assert.Greater(s.Volume, 0f);
            }
        }

        [Test] public void MeshesShowTheirOutside()
        {
            foreach (var shape in new[] { Shape.Box(Vector3.one), Solids.Dodecahedron(1f), Shape.Ball(1f), Shape.Capsule(1f, 0.5f) })
            {
                var mesh = ShapeMesh.Make(shape);
                Vector3[] v = mesh.vertices, n = mesh.normals;
                var t = mesh.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    var cross = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    if (cross.sqrMagnitude > 1e-10f) Assert.Greater(Vector3.Dot(cross.normalized, n[t[i]]), 0.5f);
                }
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [Test] public void DepthAndOverlapAreThoseOfBruteForce()
        {
            var random = new System.Random(1);
            var gjk = new Gjk();
            int inside = 0;
            for (int i = 0; i < 300; i++)
            {
                var (a, b) = Two(random);
                gjk.Run(a, b, Vector3.zero);
                float exact = BruteForce(a, b);
                if (Mathf.Abs(exact) > 1e-4f) Assert.AreEqual(exact < 0f, gjk.Overlap, $"pair {i}");
                if (!gjk.Overlap) { Assert.GreaterOrEqual(gjk.Distance, exact - 1e-3f); continue; }
                inside++;
                Assert.AreEqual(exact, gjk.Distance, 1e-3f, $"pair {i}");
            }
            Assert.Greater(inside, 100);
        }

        [Test] public void TheNormalAndTheDistanceAgreeInAllPairs()
        {
            var random = new System.Random(2);
            var gjk = new Gjk();
            for (int i = 0; i < 20000; i++)
            {
                var (a, b) = Two(random);
                gjk.Run(a, b, Vector3.zero);
                Assert.AreEqual(1f, gjk.Normal.magnitude, 1e-3f);
                Assert.AreEqual(gjk.Distance, Gap(a, b, gjk.Normal), 1.5e-3f, $"pair {i}, overlap {gjk.Overlap}");
            }
        }

        [Test] public void LastStepsNormalMakesGjkShorter()
        {
            var random = new System.Random(3);
            var gjk = new Gjk();
            int cold = 0, warm = 0;
            for (int i = 0; i < 2000; i++)
            {
                var (a, b) = Two(random);
                gjk.Run(a, b, Vector3.zero);
                if (gjk.Overlap) continue;
                cold += gjk.Steps;
                b.Position += Vector3.right * 0.01f;
                gjk.Run(a, b, gjk.Normal);
                warm += gjk.Steps;
            }
            Assert.Less(warm, cold);
        }

        [Test] public void ABoxOnAnotherTouchesAtFourCornersAndACapsuleAtTwo()
        {
            var world = new World();
            var floor = world.Add(Shape.Box(new Vector3(10f, 1f, 10f)), new Vector3(0f, -0.5f, 0f), Quaternion.identity, 0f);
            var box = world.Add(Shape.Box(Vector3.one), new Vector3(0f, 0.499f, 0f), Turn.About(Vector3.up, 0.5f), 1000f);
            var capsule = world.Add(Shape.Capsule(0.5f, 0.3f), new Vector3(3f, 0.299f, 0f), Turn.About(Vector3.forward, Mathf.PI / 2f), 1000f);
            var ball = world.Add(Shape.Ball(0.4f), new Vector3(-3f, 0.399f, 0f), Quaternion.identity, 1000f);
            var manifold = new Manifold();
            foreach (var (body, points) in new[] { (box, 4), (capsule, 2), (ball, 1) })
            {
                var c = new Contact { A = floor, B = body };
                manifold.Update(c);
                Assert.AreEqual(points, c.Count);
                Assert.AreEqual(1f, c.Normal.y, 1e-3f);
                for (int i = 0; i < points; i++) Assert.AreEqual(-0.001f, c.Points[i].Separation, 2e-4f);
            }
        }

        [Test] public void AWallStandsAndFallsAsleep()
        {
            var world = Solids.Make(Setting.Wall, 132, 1);
            var before = world.Bodies.ConvertAll(b => b.Position);
            for (int i = 0; i < 180; i++) world.Step(1f / 60f);
            for (int i = 0; i < before.Count; i++) Assert.Less(Vector3.Distance(before[i], world.Bodies[i].Position), 0.05f);
            Assert.AreEqual(0, world.Awake);
        }

        [Test] public void AnArchNeedsFriction()
        {
            foreach (var (friction, stands) in new[] { (0.6f, true), (0.2f, false) })
            {
                var world = Solids.Make(Setting.Arch, 15, 1, friction);
                for (int i = 0; i < 300; i++) world.Step(1f / 60f);
                Assert.AreEqual(stands, world.Bodies[8].Position.y > 3f, $"friction {friction}");
            }
        }

        [Test] public void DominoesFallToTheLast()
        {
            var world = Solids.Make(Setting.Dominoes, 40, 1);
            for (int i = 0; i < 480; i++) world.Step(1f / 60f);
            foreach (var b in world.Bodies) if (!b.Fixed) Assert.Less(Mathf.Abs((b.Rotation * Vector3.up).y), 0.6f, $"domino {b.Id}");
        }

        [Test] public void NothingFallsThroughTheTray()
        {
            var world = Solids.Make(Setting.Pile, 120, 3);
            for (int i = 0; i < 600; i++) world.Step(1f / 60f);
            foreach (var b in world.Bodies) Assert.Greater(b.Position.y, -0.6f);
            foreach (var c in world.Contacts) for (int i = 0; i < c.Count; i++) Assert.Greater(c.Points[i].Separation, -0.03f);
        }

        [Test] public void OnlyTheMiddleAxisTurnsOver()
        {
            var world = Solids.Make(Setting.Spin, 3, 1);
            Vector3[] axis = { Vector3.right, Vector3.forward, Vector3.up };
            var lowest = new[] { 1f, 1f, 1f };
            var energy = world.Bodies.ConvertAll(b => b.Energy);
            var momentum = world.Bodies.ConvertAll(b => b.AngularMomentum);
            for (int i = 0; i < 1800; i++)
            {
                world.Step(1f / 60f);
                for (int k = 0; k < 3; k++) lowest[k] = Mathf.Min(lowest[k], Vector3.Dot(world.Bodies[k].Rotation * axis[k], axis[k]));
            }
            Assert.Greater(lowest[0], 0.95f); Assert.Less(lowest[1], -0.9f); Assert.Greater(lowest[2], 0.95f);
            for (int k = 0; k < 3; k++)
            {
                Assert.AreEqual(1f, world.Bodies[k].Energy / energy[k], 0.01f);
                Assert.Less((world.Bodies[k].AngularMomentum - momentum[k]).magnitude / momentum[k].magnitude, 0.01f);
            }
        }

        [Test] public void ABallReturnsToTheHeightItsBounceSays()
        {
            var world = new World();
            world.Add(Shape.Box(new Vector3(20f, 1f, 20f)), new Vector3(0f, -0.5f, 0f), Quaternion.identity, 0f);
            var ball = world.Add(Shape.Ball(0.5f), new Vector3(0f, 3f, 0f), Quaternion.identity, 1000f);
            ball.Bounce = 0.8f;
            float top = 0f;
            bool up = false;
            for (int i = 0; i < 200 && !(up && ball.Velocity.y < 0f); i++)
            {
                world.Step(1f / 60f);
                up |= ball.Velocity.y > 0.5f;
                if (up) top = Mathf.Max(top, ball.Position.y - 0.5f);
            }
            Assert.AreEqual(0.64f, top / 2.5f, 0.03f);
        }

        [Test] public void ACollisionKeepsBothMomenta()
        {
            var world = new World { Gravity = Vector3.zero, Sleeping = false };
            var random = new System.Random(4);
            var a = world.Add(Solids.Dodecahedron(0.5f), new Vector3(-1.5f, 0.1f, 0f), Solids.AnyTurn(random), 1000f);
            var b = world.Add(Solids.Rock(random, 0.6f), new Vector3(1.5f, -0.1f, 0.1f), Solids.AnyTurn(random), 1000f);
            foreach (var x in world.Bodies) x.Drag = 0f;
            a.Velocity = Vector3.right * 3f; b.Velocity = Vector3.left * 2f; b.Spin = new Vector3(1f, 2f, 0f);
            Vector3 Linear() => a.Velocity * a.Mass + b.Velocity * b.Mass;
            Vector3 Angular() => a.AngularMomentum + b.AngularMomentum + Vector3.Cross(a.Position, a.Velocity * a.Mass) + Vector3.Cross(b.Position, b.Velocity * b.Mass);
            Vector3 p = Linear(), l = Angular();
            bool touched = false;
            for (int i = 0; i < 120; i++) { world.Step(1f / 60f); touched |= world.Contacts.Count > 0; }
            Assert.IsTrue(touched);
            Assert.Less((Linear() - p).magnitude, 0.01f * a.Mass * 3f);
            Assert.Less((Angular() - l).magnitude, 0.03f * a.Mass);
        }

        [Test] public void TheTreeFindsTheSamePairsAsAskingEverybody()
        {
            var world = Solids.Make(Setting.Pile, 150, 2);
            for (int i = 0; i < 120; i++) world.Step(1f / 60f);
            foreach (var b in world.Bodies) b.Bound(0f);
            world.Tree.Build(world.Bodies);
            var found = new List<int>();
            foreach (var a in world.Bodies)
            {
                found.Clear();
                world.Tree.Query(a.Min, a.Max, found, new Stack<int>());
                found.Sort();
                var all = new List<int>();
                foreach (var b in world.Bodies)
                    if (a.Min.x <= b.Max.x && a.Max.x >= b.Min.x && a.Min.y <= b.Max.y && a.Max.y >= b.Min.y && a.Min.z <= b.Max.z && a.Max.z >= b.Min.z) all.Add(b.Id);
                CollectionAssert.AreEqual(all, found);
            }
        }

        [Test] public void TheSameSceneGivesTheSameResult()
        {
            Vector3 Run()
            {
                var world = Solids.Make(Setting.Pile, 60, 9);
                for (int i = 0; i < 200; i++) world.Step(1f / 60f);
                return world.Bodies[40].Position;
            }
            Assert.AreEqual(Run(), Run());
        }
    }
}
