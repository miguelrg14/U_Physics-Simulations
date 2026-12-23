// Miguel Rodríguez Gallego
using System.Globalization;
using UnityEngine;

namespace PhysicsSim.Shared
{
    /// <summary> Numbers are written the English way (0.5 and 1,000), whatever the language of the computer </summary>
    internal static class Numbers
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Set() => CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
    }
}
