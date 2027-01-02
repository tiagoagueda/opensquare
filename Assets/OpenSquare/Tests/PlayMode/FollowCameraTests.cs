using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Cameras;
using OpenSquare.Presentation.Cameras;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace OpenSquare.Tests.PlayMode
{
    /// <summary>A followed vehicle stays put on the screen (#1747).</summary>
    public class FollowCameraTests
    {
        sealed class Car : ICameraTarget
        {
            public string Name => "car";
            public CameraTargetKind Kind => CameraTargetKind.Vehicle;
            public bool IsValid => true;
            public float3 Position { get; set; }
            public float3 Forward => new float3(0f, 0f, 1f);
            public float Height => 1.5f;
            public float EyeHeight => 1.2f;
        }

        /// <summary>Looks where traffic is drawn: in LateUpdate, at the default order.</summary>
        sealed class Drawn : MonoBehaviour
        {
            public Car Car;
            public Transform Camera;
            public readonly List<float> Behind = new List<float>();

            void LateUpdate() => Behind.Add(Car.Position.z - Camera.position.z);
        }

        GameObject m_Camera, m_Probe;

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(m_Camera);
            Object.Destroy(m_Probe);
        }

        [UnityTest]
        public IEnumerator TheChaseViewKeepsItsPlaceWhenTheTargetMovesAfterUpdate()
        {
            m_Camera = new GameObject("camera", typeof(Camera));
            var controller = m_Camera.AddComponent<RtsCameraController>();
            var car = new Car();
            controller.Follow(car, FollowView.Chase);

            // Let the glide to the target finish.
            for (int i = 0; i < 120; i++) yield return new WaitForSecondsRealtime(0.02f);

            m_Probe = new GameObject("probe");
            var drawn = m_Probe.AddComponent<Drawn>();
            drawn.Car = car;
            drawn.Camera = m_Camera.transform;
            yield return null;
            drawn.Behind.Clear();

            // A coroutine goes on after every Update, as the simulation's tick does. A step
            // on every other frame, as 30 ticks a second give at 60 frames a second.
            for (int i = 0; i < 20; i++)
            {
                if (i % 2 == 0) car.Position += new float3(0f, 0f, 0.5f);
                yield return null;
            }

            Assert.Greater(drawn.Behind.Count, 10);
            foreach (float behind in drawn.Behind) Assert.AreEqual(drawn.Behind[0], behind, 0.01f);
        }
    }
}
