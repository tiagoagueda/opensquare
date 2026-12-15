using System.Collections.Generic;

namespace OpenSquare.Core.Guide
{
    /// <summary>
    /// The pages the reader has been to, with back and forward (issue #673). Opening a page after going
    /// back drops the pages that were ahead, as a browser does. The contents is page null. Unity-free.
    /// </summary>
    public sealed class GuideHistory
    {
        /// <summary>The most places remembered; the oldest go first.</summary>
        public const int Limit = 50;

        readonly List<string> m_Places = new List<string>();
        int m_At = -1;

        /// <summary>The page showing (a full id), or null for the contents; null before anything is opened.</summary>
        public string Current => m_At >= 0 ? m_Places[m_At] : null;

        public bool CanGoBack => m_At > 0;

        public bool CanGoForward => m_At >= 0 && m_At < m_Places.Count - 1;

        public int Count => m_Places.Count;

        /// <summary>Opens <paramref name="page"/> (null: the contents). Opening the page already showing changes nothing.</summary>
        public void Open(string page)
        {
            if (m_At >= 0 && m_Places[m_At] == page) return;
            if (m_At < m_Places.Count - 1) m_Places.RemoveRange(m_At + 1, m_Places.Count - m_At - 1);
            m_Places.Add(page);
            if (m_Places.Count > Limit) m_Places.RemoveAt(0);
            m_At = m_Places.Count - 1;
        }

        public bool Back()
        {
            if (!CanGoBack) return false;
            m_At--;
            return true;
        }

        public bool Forward()
        {
            if (!CanGoForward) return false;
            m_At++;
            return true;
        }
    }
}
