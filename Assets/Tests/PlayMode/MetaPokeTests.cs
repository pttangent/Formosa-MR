using System.Collections;
using NUnit.Framework;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using UnityEngine;
using UnityEngine.TestTools;

public class MetaPokeTests
{
    [UnityTest]
    public IEnumerator SelectsAtBottomAndReleasesAfterTwoMillimetres()
    {
        var root = new GameObject("Panel");
        try
        {
            root.transform.localScale = Vector3.one*.0007f;
            var plane = root.AddComponent<PlaneSurface>();
            var clip = root.AddComponent<BoundsClipper>();
            clip.Size = new Vector3(90,60,1);
            var patch = root.AddComponent<ClippedPlaneSurface>();
            patch.InjectAllClippedPlaneSurface(plane,new[]{clip});
            var button = root.AddComponent<PokeInteractable>();
            button.InjectAllPokeInteractable(patch);
            button.MinThresholds.Enabled = true;
            button.MinThresholds.MinNormal = .012f;
            button.EnterHoverNormal = .16f;
            button.ExitHoverNormal = .18f;
            var finger = new GameObject("Finger").transform;
            finger.SetParent(root.transform,false);
            var poke = finger.gameObject.AddComponent<PokeInteractor>();
            poke.InjectAllPokeInteractor(finger,.008f);
            poke.InjectOptionalTouchReleaseThreshold(.002f);
            finger.position = Vector3.back*.20f;
            yield return null;
            finger.position = Vector3.back*.12f;
            yield return null;
            yield return null;
            Assert.AreEqual(button,poke.Interactable);
            finger.position = Vector3.back*.016f;
            yield return null;
            Assert.IsNull(poke.SelectedInteractable);
            finger.position = Vector3.back*.0079f;
            yield return null;
            yield return null;
            Assert.AreEqual(button,poke.SelectedInteractable);
            finger.position = Vector3.back*.009f;
            yield return null;
            Assert.AreEqual(button,poke.SelectedInteractable);
            finger.position = Vector3.back*.0105f;
            yield return null;
            yield return null;
            Assert.IsNull(poke.SelectedInteractable);
        }
        finally { Object.Destroy(root); }
    }
}
