using System.Numerics;
using HousingStudio.Core;
using Xunit;

namespace HousingStudio.Tests;

public class TransformTests
{
    private static void Near(float expected, float actual, float tol = 1e-3f) =>
        Assert.True(MathF.Abs(expected - actual) <= tol, $"expected {expected}, got {actual}");

    private static void Near(Vector3 expected, Vector3 actual, float tol = 1e-3f) =>
        Assert.True(Vector3.Distance(expected, actual) <= tol, $"expected {expected}, got {actual}");

    [Theory]
    [InlineData(0f)]
    [InlineData(0.5f)]
    [InlineData(-2.5f)]
    [InlineData(3.1f)]
    public void WritingAndReadingBackKeepsThePlaceAndTurn(float yaw)
    {
        var pos = new Vector3(1.234f, -3.5f, 7.75f);
        var (location, rotation) = Transforms.ToFile(pos, yaw);
        var (back, backYaw) = Transforms.FromFile(location, rotation);
        Near(pos, back);
        Near(0, Transforms.AngleDiff(yaw, backYaw));
    }

    [Fact]
    public void WritesTheWaySitesBuildModelDoes()
    {
        // build/model.ts: location [x, z, y], rotation [0, 0, sin(-yaw/2), cos(-yaw/2)].
        var (location, rotation) = Transforms.ToFile(new Vector3(1, 2, 3), MathF.PI / 2);
        Assert.Equal(new double[] { 1, 3, 2 }, location);
        Assert.Equal(0, rotation[0]);
        Assert.Equal(0, rotation[1]);
        Assert.Equal(Math.Sin(-(double)(MathF.PI / 2) / 2), rotation[2]);
        Assert.Equal(Math.Cos(-(double)(MathF.PI / 2) / 2), rotation[3]);
    }

    [Fact]
    public void WritesEveryDigitTheGameHas()
    {
        // A ten-thousandth of a yalm, and a float's own odd digits: each read back as the same float.
        var spots = new[]
        {
            new Vector3(-12.3456789f, 0.0004f, 0.0001f),
            new Vector3(-8.049961f, -3.995164f, -5.5127387f),
            new Vector3(1234.567f, 1e-7f, -0.00012345f),
        };
        foreach (var at in spots)
        {
            var (location, rotation) = Transforms.ToFile(at, 2.9f);
            var (back, yaw) = Transforms.FromFile(location, rotation);
            Assert.Equal(at, back);
            Assert.Equal(2.9f, yaw);
        }
        // Two pieces a ten-thousandth apart stay apart.
        var (a, _) = Transforms.ToFile(new Vector3(1f, 2f, 3f), 0);
        var (b, _) = Transforms.ToFile(new Vector3(1.0001f, 2f, 3.0001f), 0);
        Assert.NotEqual(a[0], b[0]);
        Assert.NotEqual(a[1], b[1]);
    }

    [Fact]
    public void WritesAFloatAsItsShortestDecimal()
    {
        // Not the 17 digits it widens to: the digits the float has.
        Assert.Equal(1.2345, Transforms.Exact(1.2345f));
        Assert.Equal(0.0001, Transforms.Exact(0.0001f));
        Assert.Equal(-8.049961, Transforms.Exact(-8.049961f));
        Assert.Equal(0, Transforms.Exact(-0f));
        Assert.Equal(0, Transforms.Exact(float.NaN));
        Assert.Equal(0, Transforms.Exact(float.PositiveInfinity));
        // Every float, read back, is itself.
        var r = new Random(7);
        for (var i = 0; i < 10000; i++)
        {
            var f = (float)((r.NextDouble() - 0.5) * Math.Pow(10, r.Next(-6, 4)));
            Assert.Equal(f, (float)Transforms.Exact(f));
        }
    }

    [Fact]
    public void ReadsTheTurnAsTheMakePlacePluginDoes()
    {
        // The MakePlace plugin reads -ComputeZAngle(q) (its roll about z); check ours agrees.
        foreach (var yaw in new[] { 0.3f, -1.2f, 2.9f })
        {
            var q = Quaternion.CreateFromYawPitchRoll(0, 0, -yaw);
            var (_, ours) = Transforms.FromFile(new double[] { 0, 0, 0 }, new double[] { q.X, q.Y, q.Z, q.W });
            var siny = 2 * (q.W * q.Z + q.X * q.Y);
            var cosy = 1 - 2 * (q.Y * q.Y + q.Z * q.Z);
            Near(-MathF.Atan2(siny, cosy), ours);
        }
    }

    [Fact]
    public void TheGamesQuaternionTurnsAboutUp()
    {
        var q = Transforms.YawQuaternion(1.1f);
        Near(1.1f, Transforms.YawOf(q));
        Near(new Vector3(MathF.Sin(1.1f), 0, MathF.Cos(1.1f)), Vector3.Transform(Vector3.UnitZ, q));
    }

    [Theory]
    [InlineData(4f, 4f - 2 * MathF.PI)]
    [InlineData(-4f, -4f + 2 * MathF.PI)]
    [InlineData(7f, 7f - 2 * MathF.PI)]
    [InlineData(0.000001f, 0f)]
    public void KeepsTurnsBetweenMinusPiAndPi(float raw, float expected)
    {
        Near(expected, Transforms.TidyYaw(raw));
    }

    [Fact]
    public void AngleDiffIgnoresWholeTurns()
    {
        Near(0, Transforms.AngleDiff(MathF.PI, -MathF.PI));
        // Just either side of half a turn: 0.2 apart, not 2pi - 0.2.
        Near(0.2f, Transforms.AngleDiff(MathF.PI - 0.1f, -MathF.PI + 0.1f));
        Near(0.5f, Transforms.AngleDiff(0.25f, -0.25f));
    }

    [Fact]
    public void PlotAndWardCoordinatesGoBothWays()
    {
        var plot = new PlotSpot(4, "s", 101, -28.5f, 78, 1.5708f);
        var local = new Vector3(3, 0.5f, -2);
        var (world, worldYaw) = Transforms.PlotToWard(local, 0.4f, plot);
        var (back, backYaw) = Transforms.WardToPlot(world, worldYaw, plot);
        Near(local, back);
        Near(0.4f, backYaw);
    }

    [Fact]
    public void GardensLandWhereTheMakePlacePluginPutsThem()
    {
        // MakePlace's own table holds Empyreum's plot 4 at (101, -28.5, 78) turned -1.570796 (its
        // sign); it places a garden piece at Transform(local, about +y by -its turn) + the plot, and
        // turns it by (yaw - its turn). Decorium's table has the same plot turned +1.5708.
        const float makePlaceTurn = -1.570796f;
        var plot = new PlotSpot(4, "s", 101, -28.5f, 78, 1.5708f);
        var local = new Vector3(5, 0.25f, -3);
        var expected = Vector3.Transform(local, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -makePlaceTurn)) + new Vector3(101, -28.5f, 78);
        var (world, yaw) = Transforms.PlotToWard(local, 0.3f, plot);
        // MakePlace leaves y as the plot's plus the piece's.
        Near(expected, world);
        Near(0, Transforms.AngleDiff(0.3f - makePlaceTurn, yaw));
    }
}
