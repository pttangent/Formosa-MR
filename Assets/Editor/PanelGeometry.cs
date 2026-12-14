using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Millimetres in panel space. The front face is z=0, the solid extends away from the eyes.
static class PanelGeometry
{
    public static MeshRenderer Plate(Transform parent, Vector2 size, float radius, float depth, Color face, Color side)
    {
        var go = new GameObject("Enamel",typeof(MeshFilter),typeof(MeshRenderer));
        go.transform.SetParent(parent,false);
        var path = $"Assets/UI/Plate-{size.x}-{size.y}-{radius}-{depth}.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!mesh)
        {
            mesh = Build(size,radius,depth);
            AssetDatabase.CreateAsset(mesh,path);
        }
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        string key = ColorUtility.ToHtmlStringRGB(face)+ColorUtility.ToHtmlStringRGB(side);
        string file = $"Assets/UI/Enamel-{key}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(file);
        if (!mat)
        {
            mat = new Material(Shader.Find("Formosa/Companion Enamel"));
            mat.SetColor("_BaseColor",face);
            mat.SetColor("_Side",side);
            AssetDatabase.CreateAsset(mat,file);
        }
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = mat;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return renderer;
    }

    static Mesh Build(Vector2 size, float radius, float depth)
    {
        const int count = 36;
        var points = new List<Vector3>();
        var normals = new List<Vector3>();
        var tris = new List<int>();
        float bevel = Mathf.Min(4,depth*.4f);
        for (int row=0; row<10; row++)
        {
            float angle = (row<5 ? row-4 : row-5)*Mathf.PI/8;
            for (int j=0; j<count; j++)
            {
                int corner = j/9;
                float a = (corner + j%9/8f)*Mathf.PI*.5f;
                var outward = new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                var n = outward*Mathf.Cos(angle)+Vector3.forward*Mathf.Sin(angle);
                var centre = new Vector3((corner==0 || corner==3 ? 1:-1)*(size.x*.5f-radius),
                    (corner<2 ? 1:-1)*(size.y*.5f-radius),row<5 ? bevel : depth-bevel);
                points.Add(centre+outward*(radius-bevel)+n*bevel);
                normals.Add(n);
                int i = row*count+j, next = row*count+(j+1)%count;
                if (row>0) tris.AddRange(new[]{i-count,next-count,i,i,next-count,next});
            }
        }
        for (int j=1; j<count-1; j++)
        {
            int back = 9*count;
            tris.AddRange(new[]{0,j+1,j,back,back+j,back+j+1});
        }
        var mesh = new Mesh();
        mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetTriangles(tris,0);
        return mesh;
    }
}
