// Miguel Rodríguez Gallego
using System;
using UnityEngine;

namespace PhysicsSim.Shared
{
    /// <summary> The "View" block the fluid demos share: the choice of step, one line about it and the sliders </summary>
    public static class WaterPanel
    {
        static readonly string[] Names = { "Particles", "Depth", "Smoothed", "Normals", "Thickness", "Water" };

        static readonly string[] About =
        {
            "The simulation as it is: one shaded sphere per particle. The eye sees balls, not a surface.",
            "Each sphere writes how far it is from the camera; the nearest wins. A surface, still made of bumps.",
            "The depth, blurred only between pixels of similar distance: the bumps go, edges and drops stay.",
            "The slope of that surface, from neighbouring depths. Colour is direction: this is what light sees.",
            "How much water each ray crosses, all spheres added up (orange: foam). Thick water is darker.",
            "All together: what is behind bent by the normal, absorbed by thickness, plus sky, sun and foam.",
        };

        /// <summary> Draws the block; <paramref name="about"/> replaces the texts where a demo works differently </summary>
        public static WaterView Draw(WaterView view, ref float smoothing, float minimum, float maximum, ref float absorption,
                                     ref bool light, string[] names = null, string[] about = null)
        {
            PanelGUI.Header("View (V)");
            view = (WaterView)GUILayout.SelectionGrid((int)view, names ?? Names, 3);
            PanelGUI.Muted((about ?? About)[(int)view]);
            if (view == WaterView.Particles) return view;
            smoothing = PanelGUI.Slider("Smoothing", smoothing, minimum, maximum);
            absorption = PanelGUI.Slider("Absorption", absorption, 0f, 4f);
            light = PanelGUI.Toggle("Light quality (integrated graphics, web)", light);
            return view;
        }

        public static WaterView Next(WaterView view) => (WaterView)(((int)view + 1) % Names.Length);

        /// <summary> For captures and timings: -waterView Normals -waterQuality light|full </summary>
        public static void ReadArguments(ref WaterView view, ref bool light)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "-waterView" && Enum.TryParse(args[i + 1], true, out WaterView v)) view = v;
                if (args[i] == "-waterQuality") light = args[i + 1] == "light";
            }
        }
    }
}
