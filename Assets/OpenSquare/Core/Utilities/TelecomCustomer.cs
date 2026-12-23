namespace OpenSquare.Core.Utilities
{
    /// <summary>What private telecom operators serve one building with, at the last solve (issue #1412).</summary>
    public struct TelecomCustomer
    {
        /// <summary>The operator whose lit cable its fibre comes from, or null.</summary>
        public string FibreOperator;

        /// <summary>Premises in it that could each take a fibre line.</summary>
        public long Premises;

        /// <summary>The operator whose mast serves its phones best, or null.</summary>
        public string MobileOperator;

        /// <summary>Its residents' phones, thousandths.</summary>
        public long PhonesMilli;

        /// <summary>How well that mast's cell serves them, basis points of the take-up (<see cref="TelecomSubscribers.QualityBp"/>).</summary>
        public int QualityBp;

        public readonly bool Any => FibreOperator != null || MobileOperator != null;
    }
}
