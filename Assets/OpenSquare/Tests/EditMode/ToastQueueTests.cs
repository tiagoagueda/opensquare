using NUnit.Framework;
using OpenSquare.Core.Notifications;

namespace OpenSquare.Tests
{
    public sealed class ToastQueueTests
    {
        static Toast Make(string key, Importance importance = Importance.Warning, string title = "Short") =>
            new Toast { Key = key, Importance = importance, Title = title };

        [Test]
        public void Only_warnings_and_worse_are_urgent()
        {
            Assert.IsFalse(ToastRules.IsUrgent(Importance.Info, Importance.Info, false, false));
            Assert.IsFalse(ToastRules.IsUrgent(Importance.Notable, Importance.Info, false, false));
            Assert.IsTrue(ToastRules.IsUrgent(Importance.Warning, Importance.Info, false, false));
            Assert.IsTrue(ToastRules.IsUrgent(Importance.Critical, Importance.Warning, false, false));
        }

        [Test]
        public void The_players_filter_muting_and_snoozing_hide_a_toast()
        {
            Assert.IsFalse(ToastRules.IsUrgent(Importance.Warning, Importance.Critical, false, false));
            Assert.IsFalse(ToastRules.IsUrgent(Importance.Critical, Importance.Info, true, false));
            Assert.IsFalse(ToastRules.IsUrgent(Importance.Critical, Importance.Info, false, true));
        }

        [Test]
        public void At_most_three_show_and_the_rest_wait()
        {
            var q = new ToastQueue();
            for (int i = 0; i < 5; i++) q.Add(Make("k" + i), 0);
            Assert.AreEqual(ToastQueue.MaxShown, q.Shown.Count);
            Assert.AreEqual(2, q.Waiting);
        }

        [Test]
        public void The_same_notice_is_one_toast_with_a_count()
        {
            var q = new ToastQueue();
            q.Add(Make("a"), 0);
            q.Add(Make("a"), 1);
            q.Add(Make("a"), 2);
            Assert.AreEqual(1, q.Shown.Count);
            Assert.AreEqual(3, q.Shown[0].Count);
        }

        [Test]
        public void The_same_notice_waiting_is_counted_too()
        {
            var q = new ToastQueue();
            for (int i = 0; i < 3; i++) q.Add(Make("k" + i), 0);
            q.Add(Make("w"), 0);
            q.Add(Make("w"), 0);
            Assert.AreEqual(1, q.Waiting);
        }

        [Test]
        public void A_toast_goes_after_its_time_and_the_next_one_takes_its_place()
        {
            var q = new ToastQueue();
            for (int i = 0; i < 4; i++) q.Add(Make("k" + i), 0);
            Assert.IsFalse(q.Update(1));
            Assert.IsTrue(q.Update(100));
            Assert.AreEqual(1, q.Shown.Count);
            Assert.AreEqual("k3", q.Shown[0].Key);
            Assert.AreEqual(0, q.Waiting);
        }

        [Test]
        public void A_graver_toast_waits_ahead_of_a_milder_one()
        {
            var q = new ToastQueue();
            for (int i = 0; i < 3; i++) q.Add(Make("k" + i), 0);
            q.Add(Make("mild", Importance.Warning), 0);
            q.Add(Make("grave", Importance.Critical), 0);
            q.Dismiss(q.Shown[0]);
            q.Update(0);
            Assert.AreEqual("grave", q.Shown[2].Key);
        }

        [Test]
        public void A_toast_the_pointer_holds_stays()
        {
            var q = new ToastQueue();
            q.Add(Make("a"), 0);
            q.Shown[0].Held = true;
            q.Update(500);
            Assert.AreEqual(1, q.Shown.Count);
            q.Shown[0].Held = false;
            q.Update(510);
            Assert.AreEqual(0, q.Shown.Count);
        }

        [Test]
        public void A_flood_keeps_only_so_many_waiting()
        {
            var q = new ToastQueue();
            for (int i = 0; i < 100; i++) q.Add(Make("k" + i), 0);
            Assert.AreEqual(ToastQueue.MaxWaiting, q.Waiting);
        }

        [Test]
        public void A_graver_notice_stays_up_longer()
        {
            Assert.Greater(ToastQueue.SecondsFor(Importance.Critical, "x", ""), ToastQueue.SecondsFor(Importance.Warning, "x", ""));
            Assert.LessOrEqual(ToastQueue.SecondsFor(Importance.Info, new string('x', 2000), ""), ToastQueue.MaxSeconds);
        }

        [Test]
        public void Advisor_fixes_follow_the_check_and_default_to_none()
        {
            Assert.AreEqual("economy.budget", AdvisorFixes.For("finance.deficit")[0].Target);
            Assert.AreEqual("economy.budget", AdvisorFixes.For("services.budget.health")[0].Target);
            Assert.AreEqual("politics.panel", AdvisorFixes.For("politics.approval")[0].Target);
            Assert.AreEqual("transport.lines.panel", AdvisorFixes.For("transport.crowding")[0].Target);
            Assert.IsEmpty(AdvisorFixes.For("transport.jams"));
            Assert.IsEmpty(AdvisorFixes.For(null));
        }
    }
}
