using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Who pays an airport of parts' tower (issue #1418, decision AC6): the
    /// state's air navigation service, which charges a fee for each landing
    /// (false), or a contract tower whose posts the city pays (true).
    /// </summary>
    public sealed class SetAirportContractTowerCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;
        public readonly bool Contract;

        public string Reason { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public SetAirportContractTowerCommand(int number, bool contract)
        {
            Number = number;
            Contract = contract;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            AirportBook book = AirportEditor.Book(entityManager);
            Airport a = book.Find(Number);
            if (a?.Plan == null)
            {
                Reason = Translations.Mark("There is no such airport.");
                return;
            }

            if (a.Plan.ContractTower == Contract) return;
            a.Plan.ContractTower = Contract;
            book.Touch(a);
        }
    }

    /// <summary>
    /// Buys the wind-turbine mitigation for a surveillance radar part (issue
    /// #1418, decision AX5): its price is paid and the turbines near it no
    /// longer clutter its picture.
    /// </summary>
    public sealed class MitigateAirportRadarCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;
        public readonly int PartId;

        /// <summary>Given in the scenario editor: free of charge. Decided where the command is made, so every machine pays alike (issue #1458).</summary>
        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public MitigateAirportRadarCommand(int number, int partId)
            : this(number, partId, GameSession.IsScenarioEditor)
        {
        }

        public MitigateAirportRadarCommand(int number, int partId, bool editor)
        {
            Number = number;
            PartId = partId;
            Editor = editor;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            AirportBook book = AirportEditor.Book(entityManager);
            AirportPart radar = book.Find(Number)?.Plan?.Find(PartId);
            if (radar == null || radar.Kind != AirportPartKind.SurveillanceRadar)
            {
                Reason = Translations.Mark("There is no such part.");
                return;
            }

            if (radar.Has(AtcParts.Mitigated)) return;
            long price = AerodromeRules.Current.Atc.RadarMitigationCents;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (!Editor && budget != null && price > 0)
            {
                if (!budget.CanAfford(price))
                {
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }

                budget.Pay("construction:transport", price);
                radar.CostCents += price;
            }

            radar.Set(AtcParts.Mitigated, true);
            book.Touch(book.Find(Number));
        }
    }

    /// <summary>
    /// Draws a prohibited, restricted or danger area over the map (issue #1418,
    /// decision AX3): a circle with a floor and a ceiling. Helicopter lines go
    /// round prohibited and restricted areas; airports whose approaches cross
    /// them are warned. Refused, with <see cref="Reason"/>, when it is too small
    /// or too large or the city has drawn as many as it may.
    /// </summary>
    public sealed class AddRestrictedAreaCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly int Kind;
        public readonly float X, Z, RadiusM, FloorM, CeilingM;
        public readonly string Name;

        /// <summary>The new area's number, 0 when refused.</summary>
        public int Added { get; private set; }
        public string Reason { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public AddRestrictedAreaCommand(RestrictedAreaKind kind, float x, float z, float radiusM, float floorM, float ceilingM, string name)
        {
            Kind = (int)kind;
            X = x;
            Z = z;
            RadiusM = radiusM;
            FloorM = floorM;
            CeilingM = ceilingM;
            Name = name ?? string.Empty;
        }

        public string Validate() => CommandLimits.First(
            AirCommandLimits.At("Centre", new Unity.Mathematics.float2(X, Z)),
            CommandLimits.Range("Radius", RadiusM, -AirCommandLimits.MaxCoordinate, AirCommandLimits.MaxCoordinate),
            CommandLimits.Range("Floor", FloorM, -AirCommandLimits.MaxCoordinate, AirCommandLimits.MaxCoordinate),
            CommandLimits.Range("Ceiling", CeilingM, -AirCommandLimits.MaxCoordinate, AirCommandLimits.MaxCoordinate),
            AirCommandLimits.Name("Name", Name));

        public void Apply(EntityManager entityManager, ulong tick)
        {
            RestrictedAreaSet set = AirportSystem.Of(entityManager.World)?.Restricted;
            if (set == null || Kind < 0 || Kind > (int)RestrictedAreaKind.Danger)
            {
                // TRANSLATORS: Refusal of the restricted airspace tool: the kind of area named does not exist.
                Reason = Translations.Mark("There is no such kind of area.");
                return;
            }

            Added = set.Add(new RestrictedArea
            {
                Kind = (RestrictedAreaKind)Kind, X = X, Z = Z, RadiusM = RadiusM, FloorM = FloorM, CeilingM = CeilingM,
                Name = Name.Length > 64 ? Name.Substring(0, 64) : Name,
            }, out string reason);
            Reason = reason;
        }
    }

    /// <summary>Takes a restricted area away by its number (issue #1418).</summary>
    public sealed class RemoveRestrictedAreaCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;

        public bool Removed { get; private set; }

        public string Permission => Permissions.TransportRemove;

        public RemoveRestrictedAreaCommand(int number) => Number = number;

        public void Apply(EntityManager entityManager, ulong tick) =>
            Removed = AirportSystem.Of(entityManager.World)?.Restricted.Remove(Number) ?? false;
    }
}
