using System;
using AstralOath.Client.Bootstrap;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class WindowAspectTests
    {
        [TestCase(2348, 1320, 2348, 1320)]
        [TestCase(1920, 1080, 1920, 1079)]
        [TestCase(1920, 1040, 1850, 1040)]
        [TestCase(1280, 1024, 1280, 720)]
        [TestCase(3440, 1440, 2561, 1440)]
        [TestCase(100, 100, 100, 56)]
        [TestCase(1, 1, 1, 1)]
        [TestCase(0, 100, 0, 0)]
        [TestCase(100, -1, 0, 0)]
        [TestCase(int.MaxValue, int.MaxValue, int.MaxValue, 1207273601)]
        public void FitUsesTheLargestClientSizeWithinBothBounds(int width, int height, int expectedWidth, int expectedHeight)
        {
            var size = WindowAspect.Fit(width, height);
            Assert.That(size.Width, Is.EqualTo(expectedWidth));
            Assert.That(size.Height, Is.EqualTo(expectedHeight));
        }

        [TestCase(2348, 1320, 2348, 1320)]
        [TestCase(1600, 900, 1600, 899)]
        [TestCase(1920, 1080, 1920, 1079)]
        [TestCase(0, 0, 1, 1)]
        [TestCase(int.MinValue, int.MaxValue, 1, 1)]
        [TestCase(int.MaxValue, 1, int.MaxValue, 1207273601)]
        public void NormalizePreservesWidthAndRoundsHeight(int width, int height, int expectedWidth, int expectedHeight)
        {
            var size = WindowAspect.Normalize(width, height);
            Assert.That(size.Width, Is.EqualTo(expectedWidth));
            Assert.That(size.Height, Is.EqualTo(expectedHeight));
        }

        [TestCase(1, -487, 200, 2464, 1559, -487, 200, 2464, 1889)]
        [TestCase(2, 100, 200, 3051, 1559, 100, 200, 3051, 1889)]
        [TestCase(3, 100, -130, 2464, 1559, 100, -130, 3051, 1559)]
        [TestCase(4, -487, 180, 2464, 1559, -487, -130, 2464, 1559)]
        [TestCase(5, 100, 180, 3051, 1559, 100, -130, 3051, 1559)]
        [TestCase(6, 100, 200, 2464, 1889, 100, 200, 3051, 1889)]
        [TestCase(7, -487, 200, 2464, 1579, -487, 200, 2464, 1889)]
        [TestCase(8, 100, 200, 3051, 1579, 100, 200, 3051, 1889)]
        public void ResizeKeepsTheOppositeAnchorForEverySizingEdge(int edge, int left, int top, int right, int bottom,
            int expectedLeft, int expectedTop, int expectedRight, int expectedBottom)
        {
            var begin = new WindowAspect.Rect(100, 200, 2464, 1559);
            var actual = WindowAspect.Resize(new WindowAspect.Rect(left, top, right, bottom), begin, edge, 16, 39);
            AssertRect(actual, expectedLeft, expectedTop, expectedRight, expectedBottom);
        }

        [TestCase(0, 0)]
        [TestCase(16, 39)]
        [TestCase(24, 58)]
        [TestCase(32, 78)]
        public void ResizeConstrainsClientAreaRatherThanTheDpiDependentFrame(int frameWidth, int frameHeight)
        {
            var begin = new WindowAspect.Rect(100, 200, 2448 + frameWidth, 1520 + frameHeight);
            var proposed = new WindowAspect.Rect(100, 200, 1861 + frameWidth, 1520 + frameHeight);
            var actual = WindowAspect.Resize(proposed, begin, 2, frameWidth, frameHeight);
            AssertRect(actual, 100, 200, 1861 + frameWidth, 1190 + frameHeight);
        }

        [Test]
        public void CornerComparesProportionalChangesAgainstTheFixedDragStart()
        {
            var begin = new WindowAspect.Rect(0, 0, 2348, 1320);
            var heightDriven = WindowAspect.Resize(new WindowAspect.Rect(0, 0, 2498, 1420), begin, 8, 0, 0);
            AssertRect(heightDriven, 0, 0, 2526, 1420);
            var widthDriven = WindowAspect.Resize(new WindowAspect.Rect(0, 0, 2500, 1400), begin, 8, 0, 0);
            AssertRect(widthDriven, 0, 0, 2500, 1405);
            var next = WindowAspect.Resize(new WindowAspect.Rect(0, 0, 2500, 1399), begin, 8, 0, 0);
            AssertRect(next, 0, 0, 2500, 1405);
        }

        [Test]
        public void CornerUsesMagnitudeWhenShrinkingAndExpandingDifferentAxes()
        {
            var begin = new WindowAspect.Rect(0, 0, 2348, 1320);
            var actual = WindowAspect.Resize(new WindowAspect.Rect(0, 0, 1761, 1400), begin, 8, 0, 0);
            AssertRect(actual, 0, 0, 1761, 990);
        }

        [Test]
        public void CornerTieKeepsTheWidthChoiceStable()
        {
            var begin = new WindowAspect.Rect(0, 0, 2348, 1320);
            var actual = WindowAspect.Resize(new WindowAspect.Rect(0, 0, 2935, 990), begin, 8, 0, 0);
            AssertRect(actual, 0, 0, 2935, 1650);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(6)]
        [TestCase(7)]
        [TestCase(8)]
        public void ExtremeCoordinatesStayRepresentableAndKeepTheClientRatio(int edge)
        {
            var begin = new WindowAspect.Rect(-1174, -660, 1174, 660);
            var proposed = new WindowAspect.Rect(int.MinValue, int.MinValue, int.MaxValue, int.MaxValue);
            var actual = WindowAspect.Resize(proposed, begin, edge, 32, 78);
            Assert.That(actual.Width, Is.GreaterThan(32));
            Assert.That(actual.Height, Is.GreaterThan(78));
            AssertRatio(actual.Width - 32, actual.Height - 78);
            Assert.That(actual.Width - 32, Is.LessThanOrEqualTo(int.MaxValue));
            Assert.That(actual.Height - 78, Is.LessThanOrEqualTo(int.MaxValue));
        }

        [Test]
        public void CoordinateRoomClampsDimensionsWithoutMovingTheFixedCorner()
        {
            var begin = new WindowAspect.Rect(int.MaxValue - 1000, int.MaxValue - 1000, int.MaxValue - 100, int.MaxValue - 100);
            var proposed = new WindowAspect.Rect(begin.Left, begin.Top, int.MaxValue, int.MaxValue);
            var actual = WindowAspect.Resize(proposed, begin, 8, 16, 39);
            Assert.That(actual.Left, Is.EqualTo(begin.Left));
            Assert.That(actual.Top, Is.EqualTo(begin.Top));
            Assert.That(actual.Right, Is.LessThanOrEqualTo(int.MaxValue));
            Assert.That(actual.Bottom, Is.LessThanOrEqualTo(int.MaxValue));
            AssertRatio(actual.Width - 16, actual.Height - 39);
        }

        [Test]
        public void CrossedEdgesClampToPositiveClientDimensions()
        {
            var begin = new WindowAspect.Rect(0, 0, 2364, 1359);
            var actual = WindowAspect.Resize(new WindowAspect.Rect(0, 0, -100, -100), begin, 2, 16, 39);
            AssertRect(actual, 0, 0, 17, 40);
        }

        [TestCase(0, 0, 0)]
        [TestCase(9, 0, 0)]
        [TestCase(1, -1, 0)]
        [TestCase(1, 0, -1)]
        public void InvalidSizingInputsAreRejected(int edge, int frameWidth, int frameHeight)
        {
            var rect = new WindowAspect.Rect(0, 0, 2348, 1320);
            Assert.Throws<ArgumentOutOfRangeException>(() => WindowAspect.Resize(rect, rect, edge, frameWidth, frameHeight));
        }

        [Test]
        public void ImpossibleAnchorRoomIsRejectedRatherThanWrappingCoordinates()
        {
            var rect = new WindowAspect.Rect(int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue);
            Assert.Throws<ArgumentOutOfRangeException>(() => WindowAspect.Resize(rect, rect, 8, 16, 39));
        }

        private static void AssertRect(WindowAspect.Rect actual, int left, int top, int right, int bottom)
        {
            Assert.That(actual.Left, Is.EqualTo(left));
            Assert.That(actual.Top, Is.EqualTo(top));
            Assert.That(actual.Right, Is.EqualTo(right));
            Assert.That(actual.Bottom, Is.EqualTo(bottom));
        }

        private static void AssertRatio(long width, long height)
        {
            Assert.That(Math.Abs(width * 330 - height * 587), Is.LessThanOrEqualTo(587), "Client height must be within one pixel of the strict 587:330 ratio.");
        }
    }
}
