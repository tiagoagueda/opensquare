using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Tests
{
    /// <summary>The noise rings cut out of the airport noise layer (issue #1435, <see cref="AirportNoiseRings"/>). Unity-free.</summary>
    public class AirportNoiseRingsTests
    {
        static readonly double[] Levels = { 55, 60, 65, 70 };

        static NumberLayer Layer() => AirportNoise.Layer(new NumberLayerSet(-8000f, -8000f, 16000f, 16000f, 8f));

        /// <summary>Noise that falls evenly from a point: <paramref name="loudest"/> dB there, one less every 100.3 m.</summary>
        static double Cone(double x, double z, double cx, double cz, double loudest = 80) =>
            loudest - Math.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz)) / 100.3;

        static List<NoiseRingPiece> Pieces(Func<float, float, float> db)
        {
            NumberLayer layer = Layer();
            layer.Fill(db);
            return AirportNoiseRings.Pieces(layer, Levels);
        }

        [Test]
        public void EachLevelIsARingAtItsDistance()
        {
            List<NoiseRingPiece> pieces = Pieces((x, z) => (float)Cone(x, z, 130, -270));
            for (int n = 0; n < Levels.Length; n++)
            {
                double radius = (80 - Levels[n]) * 100.3;
                List<NoiseRingPiece> ring = pieces.Where(p => p.Level == n).ToList();
                Assert.That(ring.Count, Is.GreaterThan(20), Levels[n] + " dB");
                foreach (NoiseRingPiece p in ring)
                {
                    Assert.That(Math.Sqrt(Math.Pow(p.X0 - 130, 2) + Math.Pow(p.Z0 + 270, 2)), Is.EqualTo(radius).Within(8), Levels[n] + " dB");
                }

                double round = ring.Sum(p => Math.Sqrt(Math.Pow(p.X1 - p.X0, 2) + Math.Pow(p.Z1 - p.Z0, 2)));
                Assert.That(round, Is.EqualTo(2 * Math.PI * radius).Within(2).Percent, "once round and no more");
            }
        }

        [Test]
        public void TheRingsAreClosedAndTheLouderSideIsOnTheLeft()
        {
            // Two airports whose rings meet: where one piece ends, exactly one other starts.
            Func<double, double, double> db = (x, z) => Math.Max(Cone(x, z, -1530, 40), Cone(x, z, 1810, -90, 78));
            List<NoiseRingPiece> pieces = Pieces((x, z) => (float)db(x, z));
            for (int n = 0; n < Levels.Length; n++)
            {
                List<NoiseRingPiece> ring = pieces.Where(p => p.Level == n).ToList();
                List<(float, float)> starts = ring.Select(p => (p.X0, p.Z0)).OrderBy(p => p).ToList();
                List<(float, float)> ends = ring.Select(p => (p.X1, p.Z1)).OrderBy(p => p).ToList();
                Assert.That(starts, Is.Unique, Levels[n] + " dB");
                Assert.That(ends, Is.EqualTo(starts), Levels[n] + " dB");
                foreach (NoiseRingPiece p in ring)
                {
                    double dx = p.X1 - p.X0, dz = p.Z1 - p.Z0, length = Math.Sqrt(dx * dx + dz * dz);
                    if (length < 5) continue;
                    double mx = (p.X0 + p.X1) / 2, mz = (p.Z0 + p.Z1) / 2;
                    Assert.That(db(mx - dz / length * 30, mz + dx / length * 30), Is.GreaterThan(db(mx + dz / length * 30, mz - dx / length * 30)));
                }
            }
        }

        [Test]
        public void ASilentMapHasNoRingsAndTheSameLayerGivesTheSameOnes()
        {
            Assert.That(AirportNoiseRings.Pieces(null, Levels), Is.Empty);
            Assert.That(AirportNoiseRings.Pieces(Layer(), Levels), Is.Empty);
            Assert.That(Pieces((x, z) => 40f), Is.Empty, "quieter than every ring");
            Func<float, float, float> db = (x, z) => (float)Cone(x, z, 0, 0);
            Assert.That(Pieces(db), Is.EqualTo(Pieces(db)));
        }

        [Test]
        public void TheLevelsAreTheContoursAndWhereZoningChanges()
        {
            Assert.That(AirportNoiseRings.Levels(NoiseRules.Default), Is.EqualTo(new double[] { 55, 60, 65, 70 }));
            var rules = new NoiseRules { ZoneRefuseDb = 63, ZoneWarnDb = 0 };
            Assert.That(AirportNoiseRings.Levels(rules), Is.EqualTo(new double[] { 55, 60, 63, 65, 70 }), "homes are refused from 63 dB: its own ring");
        }
    }
}
