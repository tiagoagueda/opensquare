using System.Collections.Generic;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Roads.Paint
{
    /// <summary>One line of a parking strip, from the kerb outwards: metres along the lane, and out from the kerb.</summary>
    public readonly struct BayLine
    {
        public readonly float Along0, Out0, Along1, Out1;

        public BayLine(float along0, float out0, float along1, float out1)
        {
            Along0 = along0;
            Out0 = out0;
            Along1 = along1;
            Out1 = out1;
        }
    }

    /// <summary>What is painted in a reserved bay: a picture or a word, and where its middle is.</summary>
    public readonly struct BayMark
    {
        public readonly BayUse Use;
        public readonly float Along, Out, Length;

        public BayMark(BayUse use, float along, float outwards, float length)
        {
            Use = use;
            Along = along;
            Out = outwards;
            Length = length;
        }
    }

    /// <summary>
    /// The lines between parking bays (issue #1406), where the bays the traffic parks in really are
    /// (<see cref="KerbBays.Plan"/>): across the strip, slanting for angled parking, and a mark in every reserved bay. Pure.
    /// </summary>
    public static class BayLines
    {
        /// <summary>The bays of a parking strip <paramref name="length"/> metres long and <paramref name="width"/> wide.</summary>
        public static void Plan(in KerbParking kerb, float length, float width, IReadOnlyList<KerbStretch> closed, List<BayLine> lines, List<BayMark> marks)
        {
            float lean = kerb.Layout == ParkingLayout.Angled ? width : 0f; // 45 degrees: as far along as across
            foreach (KerbBlock block in KerbBays.Plan(kerb, length, closed))
            {
                for (int i = 0; i <= block.Bays; i++)
                {
                    float at = block.Start + i * block.BayMetres;
                    if (at > length + 0.01f) break;
                    if (at + lean <= length + 0.01f) lines.Add(new BayLine(at, 0f, at + lean, width));
                    if (i < block.Bays && block.Use != BayUse.General)
                    {
                        float middle = at + (block.BayMetres + lean) * 0.5f;
                        if (middle < length) marks.Add(new BayMark(block.Use, middle, width * 0.5f, block.BayMetres));
                    }
                }
            }
        }

        /// <summary>The picture painted in a reserved bay, or null when a word is (<see cref="Word"/>).</summary>
        public static string Symbol(BayUse use) => use switch
        {
            BayUse.Disabled => RoadSymbols.Wheelchair,
            BayUse.EvCharging => RoadSymbols.Charging,
            BayUse.Ambulance => RoadSymbols.Cross,
            _ => null,
        };

        /// <summary>The word painted in a reserved bay in a region's style; empty for none.</summary>
        public static string Word(RoadMarkingStyle style, BayUse use) => use switch
        {
            BayUse.Taxi => style.TaxiText,
            BayUse.Police => style.PoliceText,
            BayUse.Loading => style.LoadingText,
            _ => string.Empty,
        };
    }
}
