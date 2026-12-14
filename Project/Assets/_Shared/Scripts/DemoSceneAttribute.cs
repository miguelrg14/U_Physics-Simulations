// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.Shared
{
    /// <summary>
    ///     Marks the MonoBehaviour that runs a demo. The editor setup (menu <c>Lab/Rebuild scenes and build settings</c>)
    ///     creates the scene <see cref="SceneName"/> next to the script, in a sibling <c>Scenes</c> folder, with a camera,
    ///     a light and one object holding this component. The demo builds everything else at runtime, so scenes never
    ///     need to be edited by hand.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class DemoSceneAttribute : Attribute
    {
        public string SceneName { get; }

        public DemoSceneAttribute(string sceneName) => SceneName = sceneName;
    }
}
