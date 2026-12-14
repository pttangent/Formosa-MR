using Formosa.MR.HandTracking;
using UnityEngine;

namespace Formosa.MR.Rehabilitation
{
    public static class PalmMenuGesture
    {
        // The cross product reverses on the opposite hand. Invalid geometry
        // produces a zero normal and cannot open the menu.
        public static Vector3 Normal(Side side, Vector3 wrist, Vector3 index, Vector3 little)
        {
            var normal = Vector3.Cross((index+little)*.5f-wrist,index-little).normalized;
            // On a desk, fingers point along +Z. The left index is to the
            // right (+X) of its little finger, so that cross product points up.
            return side==Side.Left ? -normal : normal;
        }
    }
}
