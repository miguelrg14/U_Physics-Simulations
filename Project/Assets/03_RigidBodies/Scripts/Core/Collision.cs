// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.RigidBodies
{
    public struct ManifoldPoint
    {
        /// <summary> World point halfway between the two surfaces </summary>
        public Vec2 Position;
        /// <summary> Negative when the shapes overlap </summary>
        public float Separation;
        /// <summary> Which features (edges, vertices) made the point: the same id next step means the same contact </summary>
        public int Id;
    }

    /// <summary> Up to two contact points sharing one normal, which points from body A to body B </summary>
    public struct Manifold
    {
        public Vec2 Normal;
        public int Count;
        public ManifoldPoint P0, P1;

        public ManifoldPoint this[int i] => i == 0 ? P0 : P1;

        public void Add(Vec2 position, float separation, int id)
        {
            var p = new ManifoldPoint { Position = position, Separation = separation, Id = id };
            if (Count == 0) P0 = p; else P1 = p;
            Count++;
        }
    }

    /// <summary> Narrow phase: circles and convex polygons, separating axis test and edge clipping </summary>
    public static class Collision
    {
        public static Manifold Collide(Body a, Body b)
        {
            switch (a.Shape)
            {
                case Circle ca when b.Shape is Circle cb: return Circles(a, ca, b, cb);
                case Polygon pa when b.Shape is Circle cb: return PolygonCircle(a, pa, b, cb);
                case Circle ca when b.Shape is Polygon pb:
                {
                    var m = PolygonCircle(b, pb, a, ca);
                    m.Normal = -m.Normal;
                    return m;
                }
                default: return Polygons(a, (Polygon)a.Shape, b, (Polygon)b.Shape);
            }
        }

        static Manifold Circles(Body a, Circle ca, Body b, Circle cb)
        {
            var m = new Manifold();
            Vec2 d = b.Position - a.Position;
            float distance = d.Length;
            float separation = distance - ca.Radius - cb.Radius;
            if (separation > 0) return m;
            m.Normal = distance > 1e-6f ? d * (1f / distance) : new Vec2(0, 1);
            m.Add(a.Position + m.Normal * (ca.Radius + 0.5f * separation), separation, 0);
            return m;
        }

        static Manifold PolygonCircle(Body a, Polygon poly, Body b, Circle circle)
        {
            var m = new Manifold();
            Vec2 c = a.ToLocal(b.Position);
            float r = circle.Radius;

            // Edge the circle centre is farthest outside of (or least inside of)
            int edge = 0;
            float best = float.MinValue;
            for (int i = 0; i < poly.Vertices.Length; i++)
            {
                float s = Vec2.Dot(poly.Normals[i], c - poly.Vertices[i]);
                if (s > r) return m;
                if (s > best) { best = s; edge = i; }
            }

            Vec2 v1 = poly.Vertices[edge], v2 = poly.Vertices[(edge + 1) % poly.Vertices.Length];
            Vec2 normal;
            float separation;
            int id;
            if (best <= 0)
            {
                // Centre inside the polygon: push out through the nearest face
                normal = poly.Normals[edge];
                separation = best - r;
                id = edge;
            }
            else if (Vec2.Dot(c - v1, v2 - v1) <= 0)
            {
                // Vertex region of v1
                Vec2 d = c - v1;
                if (d.LengthSquared > r * r) return m;
                normal = d.Normalized;
                separation = d.Length - r;
                id = 100 + edge;
            }
            else if (Vec2.Dot(c - v2, v1 - v2) <= 0)
            {
                Vec2 d = c - v2;
                if (d.LengthSquared > r * r) return m;
                normal = d.Normalized;
                separation = d.Length - r;
                id = 100 + (edge + 1) % poly.Vertices.Length;
            }
            else
            {
                normal = poly.Normals[edge];
                separation = best - r;
                id = edge;
            }

            m.Normal = a.Rotation.Apply(normal);
            m.Add(b.Position - m.Normal * (r + 0.5f * separation), separation, id);
            return m;
        }

        /// <summary>
        ///     Largest separation of B from any face of A (separating axis theorem): positive means a gap along that
        ///     face normal, so the shapes do not touch
        /// </summary>
        static float MaxSeparation(Body a, Polygon pa, Body b, Polygon pb, out int edge)
        {
            // B's vertices in A's frame once, instead of transforming them for every face of A
            int count = pb.Vertices.Length;
            if (LocalVertices.Length < count) LocalVertices = new Vec2[count * 2];
            for (int j = 0; j < count; j++) LocalVertices[j] = a.ToLocal(b.ToWorld(pb.Vertices[j]));

            edge = 0;
            float best = float.MinValue;
            for (int i = 0; i < pa.Vertices.Length; i++)
            {
                Vec2 n = pa.Normals[i];
                Vec2 v = pa.Vertices[i];
                float deepest = float.MaxValue;
                for (int j = 0; j < count; j++)
                    deepest = MathF.Min(deepest, Vec2.Dot(n, LocalVertices[j] - v));
                if (deepest > best)
                {
                    best = deepest;
                    edge = i;
                }
            }
            return best;
        }

        struct ClipVertex
        {
            public Vec2 V;
            public int Id;
        }

        // Scratch buffers: the solver is single-threaded, so the narrow phase allocates nothing
        static readonly ClipVertex[] Incident = new ClipVertex[2], Clip1 = new ClipVertex[2], Clip2 = new ClipVertex[2];
        static Vec2[] LocalVertices = new Vec2[16];

        static Manifold Polygons(Body a, Polygon pa, Body b, Polygon pb)
        {
            var m = new Manifold();
            float separationA = MaxSeparation(a, pa, b, pb, out int edgeA);
            if (separationA > 0) return m;
            float separationB = MaxSeparation(b, pb, a, pa, out int edgeB);
            if (separationB > 0) return m;

            // Reference face: the one with the least overlap. Prefer A unless B is clearly better, so the choice
            // does not flip back and forth between steps (that would break warm starting)
            Body refBody, incBody;
            Polygon refPoly, incPoly;
            int refEdge;
            bool flip;
            if (separationB > separationA + 0.0005f)
            {
                refBody = b; refPoly = pb; incBody = a; incPoly = pa; refEdge = edgeB; flip = true;
            }
            else
            {
                refBody = a; refPoly = pa; incBody = b; incPoly = pb; refEdge = edgeA; flip = false;
            }

            Vec2 refNormal = refBody.Rotation.Apply(refPoly.Normals[refEdge]);

            // Incident edge: the face of the other polygon most opposed to the reference normal
            int incEdge = 0;
            float minDot = float.MaxValue;
            for (int i = 0; i < incPoly.Normals.Length; i++)
            {
                float d = Vec2.Dot(refNormal, incBody.Rotation.Apply(incPoly.Normals[i]));
                if (d < minDot) { minDot = d; incEdge = i; }
            }
            int inc2 = (incEdge + 1) % incPoly.Vertices.Length;
            var incident = Incident;
            incident[0] = new ClipVertex { V = incBody.ToWorld(incPoly.Vertices[incEdge]), Id = Feature(refEdge, incEdge, 0, flip) };
            incident[1] = new ClipVertex { V = incBody.ToWorld(incPoly.Vertices[inc2]), Id = Feature(refEdge, incEdge, 1, flip) };

            Vec2 v11 = refBody.ToWorld(refPoly.Vertices[refEdge]);
            Vec2 v12 = refBody.ToWorld(refPoly.Vertices[(refEdge + 1) % refPoly.Vertices.Length]);
            Vec2 tangent = (v12 - v11).Normalized;

            // Keep the part of the incident edge that lies between the two side planes of the reference face
            var clip1 = Clip1;
            var clip2 = Clip2;
            if (Clip(incident, clip1, -tangent, -Vec2.Dot(tangent, v11), Feature(refEdge, incEdge, 2, flip)) < 2) return m;
            if (Clip(clip1, clip2, tangent, Vec2.Dot(tangent, v12), Feature(refEdge, incEdge, 3, flip)) < 2) return m;

            float front = Vec2.Dot(refNormal, v11);
            m.Normal = flip ? -refNormal : refNormal;
            for (int i = 0; i < 2; i++)
            {
                float separation = Vec2.Dot(refNormal, clip2[i].V) - front;
                if (separation <= 0)
                    m.Add(clip2[i].V - refNormal * (0.5f * separation), separation, clip2[i].Id);
            }
            return m;
        }

        static int Feature(int refEdge, int incEdge, int slot, bool flip) =>
            (flip ? 1 : 0) | (refEdge << 1) | (incEdge << 9) | (slot << 17);

        /// <summary> Sutherland-Hodgman against one plane: keeps points with dot(n, p) ≤ offset </summary>
        static int Clip(ClipVertex[] input, ClipVertex[] output, Vec2 n, float offset, int clippedId)
        {
            int count = 0;
            float d0 = Vec2.Dot(n, input[0].V) - offset;
            float d1 = Vec2.Dot(n, input[1].V) - offset;
            if (d0 <= 0) output[count++] = input[0];
            if (d1 <= 0) output[count++] = input[1];
            if (d0 * d1 < 0)
            {
                float t = d0 / (d0 - d1);
                output[count++] = new ClipVertex { V = input[0].V + (input[1].V - input[0].V) * t, Id = clippedId };
            }
            return count;
        }
    }
}
