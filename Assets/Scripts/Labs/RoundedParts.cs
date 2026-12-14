using System.Collections.Generic;
using UnityEngine;

namespace Formosa.MR.Labs
{
    // Keep primitive bounds and colliders. Generate in metres for a constant fillet
    // radius even on the long board, then undo the object's scale for rendering.
    public static class RoundedParts
    {
        static readonly Dictionary<(PrimitiveType, Vector3), Mesh> cache = new();

        public static void Apply(GameObject go, PrimitiveType type)
        {
            if (type != PrimitiveType.Cube && type != PrimitiveType.Cylinder) return;
            var size = go.transform.localScale;
            if (size.x <= 0 || size.y <= 0 || size.z <= 0) return;
            // Uniformly scaled free-play pieces share their mesh across size settings.
            size /= size.x;
            var key = (type, size);
            if (!cache.TryGetValue(key, out var mesh) || !mesh)
            {
                var builder = new Builder(size);
                if (type == PrimitiveType.Cube) builder.Box();
                else builder.Drum();
                cache[key] = mesh = builder.Finish();
            }
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        sealed class Builder
        {
            readonly List<Vector3> vertices = new(), normals = new();
            readonly List<int> triangles = new();
            readonly Vector3 scale, inverse;
            public Builder(Vector3 size)
            {
                scale = size;
                inverse = new Vector3(1/size.x, 1/size.y, 1/size.z);
            }

            void Point(Vector3 p, Vector3 n)
            {
                vertices.Add(Vector3.Scale(p, inverse));
                normals.Add(Vector3.Scale(n, scale).normalized);
            }

            void Quad(int a, int b, int c, int d)
            {
                triangles.Add(a); triangles.Add(b); triangles.Add(c);
                triangles.Add(c); triangles.Add(b); triangles.Add(d);
            }

            public void Box()
            {
                var half = scale * .5f;
                float radius = Mathf.Min(half.x, half.y, half.z) * .38f;
                var inner = half - Vector3.one * radius;
                const int count = 8;
                float Coord(int i, float extent) => i < 4
                    ? -extent + radius * i / 3 : extent - radius * (7-i) / 3;
                for (int face = 0; face < 6; face++)
                {
                    int axis = face % 3, u = (axis+1)%3, v = (axis+2)%3;
                    if (face >= 3) (u,v) = (v,u);
                    for (int y = 0; y < count; y++)
                    for (int x = 0; x < count; x++)
                    {
                        var p = Vector3.zero;
                        p[axis] = face < 3 ? half[axis] : -half[axis];
                        p[u] = Coord(x,half[u]); p[v] = Coord(y,half[v]);
                        var centre = Vector3.Max(-inner, Vector3.Min(p,inner));
                        var n = (p-centre).normalized;
                        int i = vertices.Count;
                        Point(centre + radius*n,n);
                        if (x*y != 0) Quad(i-count-1,i-count,i-1,i);
                    }
                }
            }

            public void Drum()
            {
                const int segments = 40;
                float radius = scale.x * .5f, height = scale.y;
                float bevel = Mathf.Min(radius*.24f,height*.58f);
                for (int row = 0; row < 10; row++)
                {
                    int sign = row < 5 ? -1 : 1;
                    float angle = (row < 5 ? row-4 : row-5) * Mathf.PI / 8;
                    for (int j = 0; j < segments; j++)
                    {
                        float a = j*2*Mathf.PI/segments;
                        var radial = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                        var n = radial*Mathf.Cos(angle) + Vector3.up*Mathf.Sin(angle);
                        Point(radial*(radius-bevel) + Vector3.up*(sign*(height-bevel)) + n*bevel,n);
                        int i = row*segments+j, next = row*segments+(j+1)%segments;
                        if (row > 0) Quad(i-segments,i,next-segments,next);
                    }
                }
                for (int j = 1; j < segments-1; j++)
                {
                    int top = 9*segments;
                    triangles.Add(0); triangles.Add(j); triangles.Add(j+1);
                    triangles.Add(top); triangles.Add(top+j+1); triangles.Add(top+j);
                }
            }

            public Mesh Finish()
            {
                var mesh = new Mesh { name = "Companion fillet", hideFlags = HideFlags.HideAndDontSave };
                mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetTriangles(triangles,0);
                return mesh;
            }
        }
    }
}
