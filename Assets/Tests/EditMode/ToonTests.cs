using Formosa.MR.Labs;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class ToonTests
{
    [TestCase("LabSolid", "Companion Toon")]
    [TestCase("LabGlow", "Feedback")]
    [TestCase("Bubble", "Pearl Bubble")]
    public void SceneMaterialsReferenceShaders(string material, string shader)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Rehab/{material}.mat");
        Assert.AreEqual("Formosa/" + shader, mat.shader.name);
        Assert.IsTrue(mat.HasProperty("_BaseColor"));
    }

    [TestCase(PrimitiveType.Cube)]
    [TestCase(PrimitiveType.Cylinder)]
    public void FilletsPreserveColliderAndFaceOutward(PrimitiveType type)
    {
        var part = GameObject.CreatePrimitive(type);
        try
        {
            part.transform.localScale = type == PrimitiveType.Cube
                ? new Vector3(.32f,.03f,.1f) : new Vector3(.06f,.008f,.06f);
            var filter = part.GetComponent<MeshFilter>();
            var before = filter.sharedMesh.bounds;
            var collider = part.GetComponent<Collider>();
            RoundedParts.Apply(part,type);
            var mesh = filter.sharedMesh;
            Assert.AreSame(collider,part.GetComponent<Collider>());
            Assert.Less((mesh.bounds.size-before.size).magnitude,.002f);
            var v = mesh.vertices;
            var t = mesh.triangles;
            for (int i=0; i<t.Length; i+=3)
            {
                var a = v[t[i]];
                var normal = Vector3.Cross(v[t[i+1]]-a,v[t[i+2]]-a);
                Assert.Greater(Vector3.Dot(normal,a),0f);
            }
            RoundedParts.Apply(part,type);
            Assert.AreSame(mesh,filter.sharedMesh);
        }
        finally { Object.DestroyImmediate(part); }
    }

    [Test]
    public void PuckRestsOnSurface()
    {
        var table = new GameObject();
        try
        {
            var lab = new TabletopLab();
            lab.Begin(new LabContext { table = table.transform, mode = "slide" });
            var puck = table.GetComponentInChildren<MeshRenderer>();
            Assert.AreEqual(0, puck.bounds.min.y, .00001f);
        }
        finally { Object.DestroyImmediate(table); }
    }
}
