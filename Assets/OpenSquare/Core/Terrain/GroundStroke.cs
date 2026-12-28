namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// What one stroke of the terraform brush has moved and cost so far (issue
    /// #1810): the button held down works many steps a second, so the price of
    /// one step alone says little. Counts what was really applied.
    /// </summary>
    public sealed class GroundStroke
    {
        /// <summary>Earth dug out and brought in, m³, and what it cost, in the units of <c>TerraformResult.Cost</c>.</summary>
        public double Cut { get; private set; }
        public double Fill { get; private set; }
        public double Cost { get; private set; }

        /// <summary>Whether anything moved since <see cref="Begin"/>.</summary>
        public bool Any => Cut > 0.0 || Fill > 0.0;

        /// <summary>The button goes down: a new stroke.</summary>
        public void Begin() => Cut = Fill = Cost = 0.0;

        /// <summary>One step was applied.</summary>
        public void Add(double cut, double fill, double cost)
        {
            Cut += cut;
            Fill += fill;
            Cost += cost;
        }

        /// <summary>What a second of the button held costs, at a step's price and this many steps a second.</summary>
        public static double PerSecond(double stepCost, double stepsPerSecond) => stepCost * stepsPerSecond;

        /// <summary>
        /// The height a flattening brush works to: where the stroke started
        /// while the button is held, else where it would start, the ground
        /// under the pointer.
        /// </summary>
        public static float FlattenTo(bool held, float startedAt, float hover) => held ? startedAt : hover;
    }
}
