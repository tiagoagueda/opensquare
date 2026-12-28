using System.IO;

namespace OpenSquare.Core.Air
{
    /// <summary>The express firm in an airport's sort hub (issue #1421, decision AK2). Part of the save format (<see cref="AirportPlan"/>'s cargo block).</summary>
    public struct AirIntegrator
    {
        /// <summary>The firm's number, from 1; 0: none is there.</summary>
        public int Firm;

        /// <summary>The calendar day it moved in.</summary>
        public long SinceDay;

        /// <summary>The first day without a sort hub, a freighter stand or night operations; <see cref="long.MinValue"/>: it lacks nothing. After <see cref="AirCargoRules.IntegratorLeaveDays"/> of it the firm leaves.</summary>
        public long LacksSinceDay;

        public readonly bool IsIn => Firm > 0;

        public static AirIntegrator None => new AirIntegrator { SinceDay = long.MinValue, LacksSinceDay = long.MinValue };
    }

    /// <summary>
    /// What an airport of parts keeps of its cargo besides the parts (issue
    /// #1421): the two marks that stay once set (decisions T11 and T13,
    /// <see cref="AirportCargo.Step"/>) and its integrator.
    /// </summary>
    public sealed class AirportCargoState
    {
        /// <summary>A cargo shed has worked here: from then on the sheds decide what the airport trades, also after the last is removed (decision T11).</summary>
        public bool ShedOpened;

        /// <summary>A freighter stand has been open here: from then on freighters use freighter stands only (decision T13).</summary>
        public bool FreighterStandOpened;

        public AirIntegrator Integrator = AirIntegrator.None;

        public AirportCargoState Clone() => (AirportCargoState)MemberwiseClone();

        internal void Write(BinaryWriter w)
        {
            w.Write(ShedOpened);
            w.Write(FreighterStandOpened);
            w.Write(Integrator.Firm);
            w.Write(Integrator.SinceDay);
            w.Write(Integrator.LacksSinceDay);
        }

        internal static AirportCargoState Read(BinaryReader r) => new AirportCargoState
        {
            ShedOpened = r.ReadBoolean(),
            FreighterStandOpened = r.ReadBoolean(),
            Integrator = new AirIntegrator { Firm = r.ReadInt32(), SinceDay = r.ReadInt64(), LacksSinceDay = r.ReadInt64() },
        };
    }

    /// <summary>The cargo an airport of parts keeps (issue #1421): plan format 4.</summary>
    public sealed partial class AirportPlan
    {
        /// <summary>What is kept of its cargo; as new in a plan before format 4, which had no cargo parts.</summary>
        public AirportCargoState Cargo = new AirportCargoState();

        /// <summary>How many bytes the cargo block (<see cref="Write"/>'s last, format 4) takes: what a test cuts off to make an older plan.</summary>
        public int CargoBlockBytes()
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) Cargo.Write(w);
            return (int)ms.Length;
        }
    }
}
