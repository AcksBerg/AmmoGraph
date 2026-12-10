using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AmmoGraph.Client
{
    internal static class OwnedPhysicsSceneRelease
    {
        static readonly Guid VerifiedUnityModule = new Guid("b4e80bd2-96bc-48ba-89d9-31486f299d70");

        internal static AsyncOperation Release(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return null;
            // Synchronous release is attempted solely for the addon's verified, additive private physics scenes.
            if (typeof(SceneManager).Module.ModuleVersionId != VerifiedUnityModule ||
                !scene.name.StartsWith("AmmoGraph ", StringComparison.Ordinal) ||
                scene == SceneManager.GetActiveScene() ||
                scene.GetPhysicsScene().Equals(Physics.defaultPhysicsScene))
                throw new InvalidOperationException("The private scene release contract was not verified.");
            var physics = scene.GetPhysicsScene();
#pragma warning disable 618
            bool accepted = SceneManager.UnloadScene(scene);
#pragma warning restore 618
            if (accepted && !scene.IsValid() && !physics.IsValid()) return null;
            if (scene.IsValid() && scene.isLoaded) return SceneManager.UnloadSceneAsync(scene);
            throw new InvalidOperationException("The private scene and its physics lifetime did not settle together.");
        }
    }
}
