// Miguel Rodríguez Gallego
using System;
using System.Threading.Tasks;

namespace PhysicsSim.Shared
{
    /// <summary>
    ///     Work on other cores where there are any. A web build has a single thread: there Parallel.For and Task.Run never
    ///     finish and freeze the page, so the same calls do the work on the spot
    /// </summary>
    public static class Threads
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        public static bool Available => false;
#else
        public static bool Available => true;
#endif

        public static void For(int from, int to, Action<int> body)
        {
            if (Available) Parallel.For(from, to, body);
            else ForHere(from, to, body);
        }

        public static Task<T> Run<T>(Func<T> work) => Available ? Task.Run(work) : RunHere(work);

        public static void ForHere(int from, int to, Action<int> body)
        {
            for (int i = from; i < to; i++) body(i);
        }

        /// <summary> A task already finished, or failed, when it is returned </summary>
        public static Task<T> RunHere<T>(Func<T> work)
        {
            try { return Task.FromResult(work()); }
            catch (Exception e) { return Task.FromException<T>(e); }
        }
    }
}
