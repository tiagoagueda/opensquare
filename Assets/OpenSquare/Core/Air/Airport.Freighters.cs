namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What an airport of parts tells its flights of freighters (issue #1421):
    /// which stands are theirs (<see cref="AirportCargo.StandTakes"/>, decision
    /// T13) and what they carry. Called at the end of <see cref="Airport.ToAirfield"/>.
    /// </summary>
    public sealed partial class Airport
    {
        /// <summary>
        /// Shuts the freighter stands to the flights, which do not tell a freighter from a
        /// passenger plane yet: such a stand is given to them as one that takes no span,
        /// as a stand no apron road reaches is. An airport without freighter stands is left as it was.
        /// </summary>
        void FillFreighters(Airfield f, AirportLayout layout)
        {
            for (int i = 0; i < f.Stands.Count; i++)
            {
                Stand s = f.Stands[i];
                if (AirportCargo.IsFreighterStand(Plan.Find(s.Id))) f.Stands[i] = new Stand(s.X, s.Y, s.Z, s.Yaw, 0.01) { Id = s.Id };
            }
        }
    }
}
