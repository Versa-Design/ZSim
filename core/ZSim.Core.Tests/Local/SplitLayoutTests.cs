using System;
using NUnit.Framework;
using ZSim.Core.Local;

namespace ZSim.Core.Tests.Local
{
    public class SplitLayoutTests
    {
        [Test]
        public void One_rider_has_the_whole_screen()
        {
            Assert.That(SplitLayout.Pane(0, 1), Is.EqualTo(new PaneRect(0, 0, 1, 1)));
        }

        [Test]
        public void Two_riders_share_it_left_and_right()
        {
            Assert.That(SplitLayout.Pane(0, 2), Is.EqualTo(new PaneRect(0, 0, 0.5, 1)));
            Assert.That(SplitLayout.Pane(1, 2), Is.EqualTo(new PaneRect(0.5, 0, 0.5, 1)));
        }

        [TestCase(3)]
        [TestCase(4)]
        public void Three_and_four_riders_take_quarters_in_reading_order(int count)
        {
            Assert.That(SplitLayout.Pane(0, count), Is.EqualTo(new PaneRect(0, 0.5, 0.5, 0.5)));
            Assert.That(SplitLayout.Pane(1, count), Is.EqualTo(new PaneRect(0.5, 0.5, 0.5, 0.5)));
            Assert.That(SplitLayout.Pane(2, count), Is.EqualTo(new PaneRect(0, 0, 0.5, 0.5)));
            if (count == 4)
            {
                Assert.That(SplitLayout.Pane(3, count), Is.EqualTo(new PaneRect(0.5, 0, 0.5, 0.5)));
            }
        }

        [Test]
        public void Only_three_riders_leave_a_spare_quarter()
        {
            Assert.That(SplitLayout.SparePane(3, out PaneRect spare), Is.True);
            Assert.That(spare, Is.EqualTo(new PaneRect(0.5, 0, 0.5, 0.5)));
            Assert.That(SplitLayout.SparePane(1, out _), Is.False);
            Assert.That(SplitLayout.SparePane(2, out _), Is.False);
            Assert.That(SplitLayout.SparePane(4, out _), Is.False);
        }

        [Test]
        public void Panes_cover_the_screen_without_overlap()
        {
            for (int count = 1; count <= SplitLayout.MaxPanes; count++)
            {
                double area = 0;
                for (int i = 0; i < count; i++)
                {
                    PaneRect pane = SplitLayout.Pane(i, count);
                    area += pane.Width * pane.Height;
                    for (int j = 0; j < i; j++)
                    {
                        PaneRect other = SplitLayout.Pane(j, count);
                        bool apart = pane.X >= other.X + other.Width || other.X >= pane.X + pane.Width || pane.Y >= other.Y + other.Height || other.Y >= pane.Y + pane.Height;
                        Assert.That(apart, Is.True, count + " panes: " + i + " overlaps " + j);
                    }
                }

                if (SplitLayout.SparePane(count, out PaneRect spare))
                {
                    area += spare.Width * spare.Height;
                }

                Assert.That(area, Is.EqualTo(1.0).Within(1e-12));
            }
        }

        [Test]
        public void Rejects_counts_and_indices_out_of_range()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SplitLayout.Pane(0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => SplitLayout.Pane(0, 5));
            Assert.Throws<ArgumentOutOfRangeException>(() => SplitLayout.Pane(2, 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => SplitLayout.Pane(-1, 2));
        }
    }
}
