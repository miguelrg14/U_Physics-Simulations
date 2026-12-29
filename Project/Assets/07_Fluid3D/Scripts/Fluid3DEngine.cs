// Miguel Rodríguez Gallego
using System;
using UnityEngine;

namespace PhysicsSim.Fluid3D
{
    public enum FluidEngineKind { Compute, Cpu }

    /// <summary> What the two engines of the 3D fluid share: the model of <see cref="Sph3DReference"/> and the mouse force </summary>
    public abstract class Fluid3DEngine : IDisposable
    {
        public Sph3DSettings Settings { get; protected set; }
        public int Capacity { get; protected set; }
        public int Count { get; protected set; }
        public abstract int CellCount { get; }

        /// <summary> Mouse force, in world space </summary>
        public Vector3 InteractionPoint;
        public float InteractionStrength, InteractionRadius = 1f;

        /// <summary> Uploads particles (positions and velocities as xyz triples) </summary>
        public abstract void Load(Vector3[] p, Vector3[] v, int count);
        public abstract void Step(float dt);
        public abstract void Dispose();

        /// <summary> Set by tests to run what a device without compute shaders runs </summary>
        public static bool ForceCpu;

        /// <summary> The value that follows a flag on the command line, such as <c>-fluidEngine cpu</c>, or null </summary>
        public static string Argument(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, flag);
            return i >= 0 && i + 1 < args.Length ? args[i + 1].ToLowerInvariant() : null;
        }

        /// <summary> -fluidZoom 0.8 brings the demo's camera closer, for pictures </summary>
        public static float Zoom => float.TryParse(Argument("-fluidZoom"), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float zoom) && zoom > 0f ? zoom : 1f;

        /// <summary> Compute where the device has it, unless the CPU engine is asked for </summary>
        public static FluidEngineKind Preferred =>
            ForceCpu || !GpuFluid3D.Supported || Argument("-fluidEngine") == "cpu" ? FluidEngineKind.Cpu : FluidEngineKind.Compute;

        public static string Describe(FluidEngineKind kind) =>
            kind == FluidEngineKind.Compute ? "SPH in compute shaders (GPU)" : "SPH on the CPU, in Burst jobs";
    }
}
