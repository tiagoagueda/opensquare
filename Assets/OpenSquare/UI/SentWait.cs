using OpenSquare.Commands;
using OpenSquare.Commands.Multiplayer;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The waiting state of a button whose command goes round the session (M13 wave 4): after a click in a
    /// multiplayer session the button waits, with "Sent. Waiting for the session to confirm." as its reason,
    /// until the command is applied or refused (<see cref="SentCommands.Done"/>) or <see cref="Seconds"/> have
    /// passed, and a second click is ignored. Alone there is no round trip, so it never waits.
    /// </summary>
    public sealed class SentWait
    {
        /// <summary>The longest a button waits for the session, seconds.</summary>
        public const double Seconds = 10.0;

        /// <summary>The wait of the buy-back buttons: the facility inspector's and the finances' concessions tab share it.</summary>
        public static readonly SentWait BuyBack = new SentWait();

        ISimCommand m_Command;
        double m_At;

        /// <summary>Whether a command sent is still waiting for the session.</summary>
        public bool Pending => m_Command != null && !SentCommands.Done(m_Command) && Time.unscaledTimeAsDouble - m_At <= Seconds;

        /// <summary>Sends <paramref name="command"/> unless one is waiting; in a session, starts waiting for it. False when ignored.</summary>
        public bool Send(ISimCommand command)
        {
            if (Pending) return false;
            SentCommands.Send(command);
            if (MultiplayerRuntime.InSession)
            {
                m_Command = command;
                m_At = Time.unscaledTimeAsDouble;
            }

            return true;
        }
    }
}
