using System;
using System.Collections.Generic;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The rungs of the Esc ladder (issue #465), from the first asked to the
    /// last. Each press of Esc takes one step back on the first rung that has
    /// something to step back from.
    /// </summary>
    public enum EscRung
    {
        /// <summary>A modal over everything: the pause menu (closes it), the tool search.</summary>
        Modal = 0,

        /// <summary>A camera show: cinematic playback, photo mode.</summary>
        Playback = 10,

        /// <summary>The camera following something, or waiting for a pick to follow.</summary>
        Follow = 15,

        /// <summary>The tool in hand: its point or drag first, then the tool itself (the hand goes back to Look).</summary>
        Tool = 20,

        /// <summary>Any tool still in hand that has no step of its own: the HUD drops it.</summary>
        Hand = 30,

        /// <summary>The open tray: the lens list, a tool group's options.</summary>
        Tray = 40,

        /// <summary>The newest panel in a slot (the selected card, a manager, the tutorial).</summary>
        Panel = 50,

        /// <summary>Nothing else was open: the pause menu opens.</summary>
        Pause = 60,
    }

    /// <summary>
    /// One Esc ladder for the whole game (issue #465; docs/UI.md, "The hand
    /// and Esc"). Nothing reads Esc on its own: whatever Esc can close or
    /// cancel joins a rung with a step-back callback, and the HUD presses the
    /// ladder once per Esc. The rungs are asked in order, and within a rung
    /// the newest to join first; the first callback that returns true took
    /// the press. A callback returns false when it has nothing to step back
    /// from (its tool is not in hand), and the press goes on down the ladder.
    ///
    /// Typing is outside the ladder: a focused text field (the console, a
    /// search box, a name) takes Esc to leave the field, and the HUD does not
    /// press the ladder while one has the keyboard.
    ///
    /// Unity-free, so it is tested in plain .NET.
    /// </summary>
    public static class EscLadder
    {
        sealed class Step
        {
            public object Owner;
            public EscRung Rung;
            public Func<bool> Back;
            public long Order;
        }

        static readonly List<Step> s_Steps = new List<Step>();
        static readonly List<Step> s_Scratch = new List<Step>();
        static long s_Joined;

        /// <summary>The rung that took the last press, or null when nothing did.</summary>
        public static EscRung? LastTaken { get; private set; }

        /// <summary>How many steps have joined (for tests).</summary>
        public static int Count => s_Steps.Count;

        /// <summary>
        /// <paramref name="owner"/> joins <paramref name="rung"/>:
        /// <paramref name="stepBack"/> is called on Esc, and returns whether it
        /// stepped back. Joining again with the same owner and rung replaces
        /// the callback and makes it the newest. A tool joins in OnEnable and
        /// leaves in OnDisable.
        /// </summary>
        public static void Join(object owner, EscRung rung, Func<bool> stepBack)
        {
            if (owner == null || stepBack == null) return;
            Leave(owner, rung);
            s_Steps.Add(new Step { Owner = owner, Rung = rung, Back = stepBack, Order = ++s_Joined });
        }

        /// <summary>Takes every step of <paramref name="owner"/> off the ladder.</summary>
        public static void Leave(object owner)
        {
            s_Steps.RemoveAll(s => ReferenceEquals(s.Owner, owner));
        }

        /// <summary>Takes <paramref name="owner"/>'s step on one rung off the ladder.</summary>
        public static void Leave(object owner, EscRung rung)
        {
            s_Steps.RemoveAll(s => ReferenceEquals(s.Owner, owner) && s.Rung == rung);
        }

        /// <summary>
        /// One press of Esc: asks the rungs in order and stops at the first
        /// callback that steps back. False when none did.
        /// </summary>
        public static bool Press()
        {
            LastTaken = null;
            // A copy: a step may make others join or leave (a tool put down leaves).
            s_Scratch.Clear();
            s_Scratch.AddRange(s_Steps);
            s_Scratch.Sort((a, b) => a.Rung != b.Rung ? a.Rung.CompareTo(b.Rung) : b.Order.CompareTo(a.Order));
            try
            {
                foreach (Step step in s_Scratch)
                {
                    if (!s_Steps.Contains(step)) continue;   // left during this press
                    if (step.Back())
                    {
                        LastTaken = step.Rung;
                        return true;
                    }
                }

                return false;
            }
            finally
            {
                s_Scratch.Clear();
            }
        }

        /// <summary>Forgets every step (a new play session, tests).</summary>
        public static void Clear()
        {
            s_Steps.Clear();
            s_Scratch.Clear();
            LastTaken = null;
        }
    }
}
