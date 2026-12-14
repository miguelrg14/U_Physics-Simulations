// Miguel Rodríguez Gallego
using NUnit.Framework;
using UnityEngine;

namespace PhysicsSim.Shared.Tests
{
    public class SharedTests
    {
        [Test]
        public void ChartSeriesNeverGrowsPastItsCapacityAndKeepsTheWholeRun()
        {
            var series = new ChartSeries(Color.white, capacity: 64);
            for (int i = 0; i < 10000; i++) series.Add(i, i * 2f);

            Assert.LessOrEqual(series.Points.Count, 64);
            Assert.Greater(series.Points.Count, 16);
            Assert.AreEqual(0f, series.Points[0].x, "the first sample is kept");
            Assert.Greater(series.Points[series.Points.Count - 1].x, 9000f, "and the end of the run is still there");
            for (int i = 1; i < series.Points.Count; i++)
                Assert.Greater(series.Points[i].x, series.Points[i - 1].x, "in order");
        }

        [Test]
        public void ChartSeriesSkipsInvalidValues()
        {
            var series = new ChartSeries(Color.white);
            series.Add(0, float.NaN);
            series.Add(1, float.PositiveInfinity);
            series.Add(2, 1f);
            Assert.AreEqual(1, series.Points.Count);
        }

        [Test]
        public void ShapeBatchShaderIsInResources()
        {
            Assert.IsNotNull(ShapeBatch.Material, "the shape shader must load from Resources so builds include it");
        }

        [Test]
        public void ShapeBatchCollectsShapesWithoutErrors()
        {
            var batch = new ShapeBatch();
            batch.Line(Vector3.zero, Vector3.one, Color.red);
            batch.Circle(Vector3.zero, 1f, Color.green);
            batch.Disc(Vector3.zero, 1f, Color.blue);
            batch.ThickLine(Vector3.zero, Vector3.right, 0.1f, Color.white);
            batch.Trail(new[] { Vector3.zero, Vector3.up, Vector3.right }, Color.white);
            Assert.DoesNotThrow(batch.Render);
            batch.Dispose();
        }

        [Test]
        public void OverlayFontNeverGoesBelowEightPixels()
        {
            Assert.AreEqual(8, OverlayScale.Font(2f, 0.75f));
            Assert.AreEqual(30, OverlayScale.Font(15f, 2f));
        }
    }
}
