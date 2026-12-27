using System.Numerics;
using Chum.Presentation;

namespace Chum.Game
{
    /// <summary>Where a point of a creature's skin is right now, given where it sits in the bind pose. Blood should come out of the tail where the tail is, not where it was modelled.</summary>
    public static class BodyPoint
    {
        public static Vector3 Now(ICreatureAnimator body, Vector3 bind)
        {
            var bones = body.Skeleton; var pose = body.Pose; int best = -1; float near = float.MaxValue;
            // A bone that is folded away (a lost limb) carries nothing any more.
            if (pose != null) for (int i = 0; i < pose.Length && i < bones.BindPosition.Length; i++) { float d = Vector3.DistanceSquared(bones.BindPosition[i], bind); if (d < near && pose[i].Scale > 0.01f) { near = d; best = i; } }
            var at = best < 0 ? bind : pose[best].Position + Vector3.Transform(bind - bones.BindPosition[best], pose[best].Rotation) * pose[best].Scale;
            return body.RootPosition + Vector3.Transform(at * body.RootScale, body.RootRotation);
        }
    }
}
