using System.Collections.Generic;
using OpenSquare.Core.Transit;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class TransportSystem
    {
        /// <summary>The validators on board of the city's own vehicles a month, cents (#1549): part of the fleet's monthly line.</summary>
        long m_ValidatorMonthlyCents;

        /// <summary>
        /// What the validators on board cost a month (#1549, <see cref="FareChecks.ValidatorYearlyCents"/>): for each line the
        /// municipality's own company runs with fares checked on board, its vehicles in service times their validators' price
        /// over their life and upkeep, each by its own type's doors (#1577). The budget's fleet line is set again when it changes.
        /// </summary>
        void KeepValidatorUpkeep(List<BusLineInput> lines)
        {
            long yearly = 0;
            foreach (BusLineInput input in lines)
            {
                if (!input.Fare.OnBoard || input.Buses <= 0 || !PaidByCity(input.Operator)) continue;
                TransitVehicleType own = TransitVehicleCatalog.Type(input.VehicleType);
                var vehicles = new List<TransitVehicleType>(input.Buses);
                for (int i = 0; i < input.Buses; i++)
                {
                    vehicles.Add((i < input.VehicleTypes.Count ? TransitVehicleCatalog.Type(input.VehicleTypes[i]) : null) ?? own);
                }

                yearly += FareChecks.FleetValidatorYearlyCents(input.Fare, vehicles);
            }

            long monthly = yearly / 12;
            if (monthly == m_ValidatorMonthlyCents) return;
            m_ValidatorMonthlyCents = monthly;
            m_Upkeep = -1; // KeepUpkeep sets the fleet's line again
        }

        /// <summary>What one vehicle of a line's validators costs a year, cents, for the lines panel (0 off board or for an old save's line).</summary>
        public static long ValidatorYearlyCents(in LineFareCheck check, TransitVehicleType type) =>
            type == null ? 0 : FareChecks.ValidatorYearlyCents(check, type.Doors);
    }
}
