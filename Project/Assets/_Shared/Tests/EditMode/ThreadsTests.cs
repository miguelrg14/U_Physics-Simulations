// Miguel Rodríguez Gallego
using System;
using NUnit.Framework;
using PhysicsSim.Shared;

namespace PhysicsSim.Shared.Tests
{
    /// <summary> The single-thread path a web build takes gives the same results as the one that uses the other cores </summary>
    public class ThreadsTests
    {
        [Test]
        public void TheLoopVisitsEveryIndexOnceOnBothPaths()
        {
            var cores = new int[1000];
            var here = new int[1000];
            Threads.For(10, 1000, i => cores[i] += i);
            Threads.ForHere(10, 1000, i => here[i] += i);
            Assert.AreEqual(cores, here);
            Assert.AreEqual(0, here[9]);
            Assert.AreEqual(999, here[999]);
        }

        [Test]
        public void WorkDoneOnTheSpotComesBackFinishedOrFailed()
        {
            var good = Threads.RunHere(() => 42);
            Assert.IsTrue(good.IsCompleted);
            Assert.AreEqual(42, good.Result);
            var bad = Threads.RunHere<int>(() => throw new InvalidOperationException());
            Assert.IsTrue(bad.IsCompleted && bad.IsFaulted);
            Assert.AreEqual(42, Threads.Run(() => 42).Result);
        }
    }
}
