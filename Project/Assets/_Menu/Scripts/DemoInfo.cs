// Miguel Rodríguez Gallego
namespace PhysicsSim.Menu
{
    /// <summary>
    ///     Data shown for each demo in the main menu and in its in-demo help panel.
    ///     A demo without <see cref="Scene"/> is planned: the menu lists it but it cannot be played yet.
    /// </summary>
    public readonly struct DemoInfo
    {
        public readonly string Number;
        public readonly string Title;
        public readonly string Technique;
        public readonly string Category;
        public readonly string Description;
        /// <summary> Scene name (must be in the build profile), or null while the demo is planned </summary>
        public readonly string Scene;
        /// <summary> Controls available in the demo, one per line </summary>
        public readonly string[] Controls;
        /// <summary> What the viewer should pay attention to </summary>
        public readonly string WhatToWatch;
        /// <summary> Video, paper or repository the demo learns from </summary>
        public readonly string Inspiration;

        public bool Playable => !string.IsNullOrEmpty(Scene);

        public DemoInfo(string number, string title, string technique, string category, string description, string scene,
                        string[] controls, string whatToWatch, string inspiration)
        {
            Number = number;
            Title = title;
            Technique = technique;
            Category = category;
            Description = description;
            Scene = scene;
            Controls = controls ?? System.Array.Empty<string>();
            WhatToWatch = whatToWatch;
            Inspiration = inspiration;
        }
    }
}
