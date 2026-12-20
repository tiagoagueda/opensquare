using System;
using OpenSquare.Core.Rendering;
using OpenSquare.Simulation;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// <c>-osticklog</c> (issues #1031, #1013, #816): while it is on, the real time of every simulation tick and
    /// every frame is collected and, every <see cref="Seconds"/> of real time, written to the player log as one
    /// line starting with <see cref="TickLog.Prefix"/>: the speed asked for and reached, the ticks' median, 95th
    /// percentile and worst, how many took over 33 ms, and the frames' figures. It works in batch mode too, so
    /// a HUD script's offscreen run can be measured. It only watches.
    /// </summary>
    public sealed class TickLogger : MonoBehaviour
    {
        /// <summary>Real time between two lines.</summary>
        public const float Seconds = 10f;

        TickLog m_Log;
        float m_Next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => SimTickRateManager.Log = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Application.isEditor || !TickLog.Asked(Environment.GetCommandLineArgs())) return;
            var go = new GameObject("Tick log") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<TickLogger>();
        }

        void Awake()
        {
            m_Log = new TickLog();
            SimTickRateManager.Log = m_Log;
            m_Next = Time.realtimeSinceStartup + Seconds;
        }

        void OnDestroy()
        {
            if (SimTickRateManager.Log == m_Log) SimTickRateManager.Log = null;
        }

        void Update()
        {
            m_Log.RecordFrame(Time.unscaledDeltaTime);
            if (Time.realtimeSinceStartup < m_Next) return;
            m_Next = Time.realtimeSinceStartup + Seconds;
            int asked = GameSpeed.Paused ? 0 : GameSpeed.Multiplier;
            Debug.Log(m_Log.TakeLine(asked, GameSpeed.Paused ? null : GameSpeed.Reached.Multiplier));
        }
    }
}
