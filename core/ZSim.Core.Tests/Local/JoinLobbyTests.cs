#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSim.Core.Local;

namespace ZSim.Core.Tests.Local
{
    public class JoinLobbyTests
    {
        [Test]
        public void A_bike_takes_a_seat_after_pedalling_for_the_hold()
        {
            var lobby = new JoinLobby(holdS: 1.5);
            var joined = new List<string>();
            lobby.Joined += (id, seat) => joined.Add(id + "@" + seat);

            Assert.That(lobby.Report("a", true, 60.0, 10.0), Is.False);
            Assert.That(lobby.Progress("a", 10.75), Is.EqualTo(0.5).Within(1e-9));
            Assert.That(lobby.Report("a", true, 60.0, 11.4), Is.False);
            Assert.That(lobby.Report("a", true, 60.0, 11.5), Is.True);
            Assert.That(lobby.Report("a", true, 60.0, 11.6), Is.False, "joins once");

            Assert.That(lobby.Seats, Is.EqualTo(new[] { "a" }));
            Assert.That(lobby.SeatOf("a"), Is.EqualTo(0));
            Assert.That(lobby.Progress("a", 12.0), Is.EqualTo(1.0));
            Assert.That(joined, Is.EqualTo(new[] { "a@0" }));
        }

        [Test]
        public void A_pause_in_the_pedalling_starts_the_hold_again()
        {
            var lobby = new JoinLobby(holdS: 1.0);
            lobby.Report("a", true, 50.0, 0.0);
            lobby.Report("a", true, 10.0, 0.8);
            Assert.That(lobby.Progress("a", 0.9), Is.EqualTo(0.0));
            Assert.That(lobby.Report("a", true, 50.0, 1.2), Is.False);
            Assert.That(lobby.Report("a", true, 50.0, 2.1), Is.False);
            Assert.That(lobby.Report("a", true, 50.0, 2.2), Is.True);
        }

        [Test]
        public void A_slow_turn_of_the_cranks_is_not_enough()
        {
            var lobby = new JoinLobby(joinCadenceRpm: 30.0, holdS: 0.5);
            for (int i = 0; i < 100; i++)
            {
                Assert.That(lobby.Report("a", true, 29.0, i * 0.1), Is.False);
            }

            Assert.That(lobby.Seats, Is.Empty);
        }

        [Test]
        public void Seats_go_in_joining_order_whatever_the_reporting_order()
        {
            var lobby = new JoinLobby(holdS: 1.0);
            // c starts first, then a, then b; all are reported every 100 ms in alphabetical order.
            for (int step = 0; step <= 40; step++)
            {
                double now = step * 0.1;
                lobby.Report("a", true, now >= 1.0 ? 70.0 : 0.0, now);
                lobby.Report("b", true, now >= 2.0 ? 70.0 : 0.0, now);
                lobby.Report("c", true, 70.0, now);
            }

            Assert.That(lobby.Seats, Is.EqualTo(new[] { "c", "a", "b" }));
        }

        [Test]
        public void The_lobby_holds_four_riders_and_no_more()
        {
            var lobby = new JoinLobby(holdS: 0.0);
            foreach (string id in new[] { "a", "b", "c", "d", "e" })
            {
                lobby.Report(id, true, 80.0, 1.0);
            }

            Assert.That(lobby.Seats, Is.EqualTo(new[] { "a", "b", "c", "d" }));
            Assert.That(lobby.IsFull, Is.True);
            Assert.That(lobby.SeatOf("e"), Is.EqualTo(-1));

            // A seat comes free: the fifth bike, still pedalling, takes it.
            lobby.Report("b", false, 0.0, 2.0);
            Assert.That(lobby.Report("e", true, 80.0, 2.1), Is.True);
            Assert.That(lobby.Seats, Is.EqualTo(new[] { "a", "c", "d", "e" }));
        }

        [Test]
        public void A_two_rider_lobby_stops_at_two()
        {
            var lobby = new JoinLobby(maxRiders: 2, holdS: 0.0);
            lobby.Report("a", true, 80.0, 0.0);
            lobby.Report("b", true, 80.0, 0.0);
            lobby.Report("c", true, 80.0, 0.0);
            Assert.That(lobby.Seats, Is.EqualTo(new[] { "a", "b" }));
        }

        [Test]
        public void A_bike_that_disconnects_gives_its_seat_up_and_the_others_move_up()
        {
            var lobby = new JoinLobby(holdS: 0.0);
            var left = new List<string>();
            lobby.Left += left.Add;
            lobby.Report("a", true, 80.0, 0.0);
            lobby.Report("b", true, 80.0, 0.0);
            lobby.Report("c", true, 80.0, 0.0);

            lobby.Report("a", false, 0.0, 1.0);

            Assert.That(lobby.Seats, Is.EqualTo(new[] { "b", "c" }));
            Assert.That(left, Is.EqualTo(new[] { "a" }));
            Assert.That(lobby.SeatOf("b"), Is.EqualTo(0));

            // Back on the air and pedalling: it joins again, at the back.
            Assert.That(lobby.Report("a", true, 80.0, 2.0), Is.True);
            Assert.That(lobby.Seats, Is.EqualTo(new[] { "b", "c", "a" }));
        }

        [Test]
        public void A_rider_keeps_the_seat_when_the_pedalling_stops()
        {
            var lobby = new JoinLobby(holdS: 0.0);
            lobby.Report("a", true, 80.0, 0.0);
            lobby.Report("a", true, 0.0, 5.0);
            Assert.That(lobby.Seats, Is.EqualTo(new[] { "a" }));
        }

        [Test]
        public void A_removed_rider_must_stop_before_joining_again()
        {
            var lobby = new JoinLobby(holdS: 0.5);
            lobby.Report("a", true, 80.0, 0.0);
            lobby.Report("a", true, 80.0, 0.5);
            Assert.That(lobby.Remove("a"), Is.True);
            Assert.That(lobby.Remove("a"), Is.False);

            for (int i = 0; i < 30; i++)
            {
                Assert.That(lobby.Report("a", true, 80.0, 1.0 + (i * 0.1)), Is.False, "still spinning");
            }

            Assert.That(lobby.Progress("a", 3.0), Is.EqualTo(0.0));
            lobby.Report("a", true, 0.0, 4.0);
            lobby.Report("a", true, 80.0, 5.0);
            Assert.That(lobby.Report("a", true, 80.0, 5.5), Is.True);
        }

        [Test]
        public void Clear_empties_the_lobby()
        {
            var lobby = new JoinLobby(holdS: 0.0);
            int left = 0;
            lobby.Left += _ => left++;
            lobby.Report("a", true, 80.0, 0.0);
            lobby.Report("b", true, 80.0, 0.0);
            lobby.Clear();
            Assert.That(lobby.Seats, Is.Empty);
            Assert.That(left, Is.EqualTo(2));
            Assert.That(lobby.Report("a", true, 80.0, 1.0), Is.True);
        }

        [Test]
        public void Arguments_are_checked()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new JoinLobby(maxRiders: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new JoinLobby(maxRiders: 5));
            Assert.Throws<ArgumentOutOfRangeException>(() => new JoinLobby(joinCadenceRpm: 0.0));
            Assert.Throws<ArgumentException>(() => new JoinLobby().Report(string.Empty, true, 80.0, 0.0));
        }
    }
}
