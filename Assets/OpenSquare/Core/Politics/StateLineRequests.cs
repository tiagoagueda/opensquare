using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenSquare.Core.Politics
{
    // The lines the state runs at the town's request (issue #893): a granted request of
    // LobbyKind.Line remembers the number of the line the national operator opened for it, so
    // the request's card and the line's card point at each other. Saved from politics version 12.

    public sealed partial class PoliticsWorld
    {
        /// <summary>
        /// The national operator opened (or changed) line <paramref name="lineNumber"/> for a granted request of
        /// <see cref="LobbyKind.Line"/>. False when there is no such granted request.
        /// </summary>
        public bool RecordStateLine(int requestId, int lineNumber)
        {
            LobbyRequest r = Lobby(requestId);
            if (r == null || r.Kind != LobbyKind.Line || r.Stage != LobbyStage.Granted || lineNumber <= 0)
            {
                return false;
            }

            r.LineNumber = lineNumber;
            return true;
        }

        /// <summary>The newest granted request the state runs line <paramref name="lineNumber"/> for, or null.</summary>
        public LobbyRequest StateLineRequest(int lineNumber)
        {
            for (int i = m_Lobbies.Count - 1; i >= 0; i--)
            {
                LobbyRequest r = m_Lobbies[i];
                if (r.Kind == LobbyKind.Line && r.LineNumber == lineNumber && lineNumber > 0) return r;
            }

            return null;
        }

        // ---------- saving (politics version 12) ----------

        void WriteStateLines(BinaryWriter o)
        {
            List<LobbyRequest> lines = m_Lobbies.Where(r => r.LineNumber > 0).ToList();
            o.Write(lines.Count);
            foreach (LobbyRequest r in lines)
            {
                o.Write(r.Id);
                o.Write(r.LineNumber);
            }
        }

        void ReadStateLines(BinaryReader i)
        {
            int count = i.ReadInt32();
            if (count < 0 || count > m_Lobbies.Count)
            {
                throw new InvalidDataException($"politics save has lines run by the state for {count} of {m_Lobbies.Count} lobbying requests");
            }

            for (int k = 0; k < count; k++)
            {
                int id = i.ReadInt32();
                int number = i.ReadInt32();
                LobbyRequest r = Lobby(id);
                if (r == null || number <= 0)
                {
                    throw new InvalidDataException($"politics save has the state running line {number} for request {id}, which it does not have");
                }

                r.LineNumber = number;
            }
        }
    }
}
