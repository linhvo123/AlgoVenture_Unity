using AlgoVenture.Features.Learning;
using NUnit.Framework;
using UnityEngine;

namespace AlgoVenture.Tests
{
    public sealed class WrappedSwapPathTests
    {
        [TestCase(314f, 329f, true)]
        [TestCase(400f, 189f, true)]
        [TestCase(400f, 180f, true)]
        [TestCase(400f, 150f, false)]
        [TestCase(400f, 89f, false)]
        [TestCase(730f, 150f, false)]
        public void SwapsStayOnTheBoardAndClearAllOtherTiles(float screenWidth, float availableHeight, bool expectWrapped)
        {
            bool wrapped = ArraySwapPath.LayoutTouchBoard(8, screenWidth, availableHeight,
                out float width, out float gap, out float singleRowFlightHeight);
            Assert.That(wrapped, Is.EqualTo(expectWrapped));
            float height = width * 104 / 96;
            float pitch = width + gap;
            float rowPitch = wrapped ? ArraySwapPath.WrappedRowPitch(height, availableHeight) : 0;
            int columns = wrapped ? 4 : 8;
            var size = new Vector2(width, height);
            float flightRoom = wrapped ? 0 : (singleRowFlightHeight - height) / 2;
            var bounds = new Rect(0, -flightRoom, (columns - 1) * pitch + width,
                wrapped ? rowPitch + height : singleRowFlightHeight);
            Assert.That(bounds.width, Is.LessThanOrEqualTo(screenWidth));
            Assert.That(bounds.height, Is.LessThanOrEqualTo(availableHeight + .01f));
            var slots = new Rect[8];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = new Rect(BubbleLessonView.ArraySlotPoint(i, columns, pitch, rowPitch), size);

            for (int from = 0; from < slots.Length; from++)
            for (int to = 0; to < slots.Length; to++)
            {
                if (from == to) continue;
                for (int frame = 0; frame <= 40; frame++)
                {
                    Vector2 a, b;
                    float scale;
                    if (wrapped)
                        ArraySwapPath.SampleWrapped(frame / 40f, from, to, pitch, rowPitch, width, height,
                            out a, out b, out scale);
                    else
                    {
                        ArraySwapPath.Sample(frame / 40f, Mathf.Abs(to - from), width, height, availableHeight,
                            out float travel, out float arc, out scale, singleRowFlightHeight);
                        float direction = Mathf.Sign(to - from);
                        a = new Vector2(Mathf.Lerp(from, to, travel) * pitch, -arc * direction);
                        b = new Vector2(Mathf.Lerp(to, from, travel) * pitch, arc * direction);
                    }
                    var inset = size * ((1 - scale) / 2);
                    var first = new Rect(a + inset, size * scale);
                    var second = new Rect(b + inset, size * scale);
                    string step = $"swap {from} / {to}, frame {frame}";
                    Assert.That(scale, Is.GreaterThanOrEqualTo(.459f), step);
                    Assert.That(first.Overlaps(second), Is.False, step);
                    foreach (var tile in new[] { first, second })
                    {
                        Assert.That(tile.xMin, Is.GreaterThanOrEqualTo(-.01f), step);
                        Assert.That(tile.yMin, Is.GreaterThanOrEqualTo(bounds.yMin - .01f), step);
                        Assert.That(tile.xMax, Is.LessThanOrEqualTo(bounds.xMax + .01f), step);
                        Assert.That(tile.yMax, Is.LessThanOrEqualTo(bounds.yMax + .01f), step);
                        for (int i = 0; i < slots.Length; i++)
                        {
                            if (i == from || i == to) continue;
                            Assert.That(tile.Overlaps(slots[i]), Is.False, step);
                            var label = new Rect(slots[i].x, slots[i].y - ArraySwapPath.LabelSpace - flightRoom, width, 18);
                            Assert.That(tile.Overlaps(label), Is.False, step);
                        }
                    }
                    if (frame == 0 || frame == 40)
                    {
                        Assert.That(first, Is.EqualTo(slots[frame == 0 ? from : to]), step);
                        Assert.That(second, Is.EqualTo(slots[frame == 0 ? to : from]), step);
                    }
                }
            }
        }
    }
}
