using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

public class TrainingSceneTests
{
    [Test]
    public void TrainingScene_HasTrainingObjectWithRigidbody()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Training.unity");
        var go = GameObject.Find("TrainingObject");
        Assert.IsNotNull(go, "TrainingObject missing");
        Assert.IsNotNull(go.GetComponent<Rigidbody>(), "Rigidbody missing");
    }
}
