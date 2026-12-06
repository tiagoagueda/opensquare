using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Keys;
using OpenSquare.Simulation;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using OpenSquare.Presentation.Tools;

namespace OpenSquare.Presentation
{
    /// <summary>
    /// Keyboard controls for time until the first game UI exists:
    /// Space pauses, period and comma speed up and slow down (<see cref="GameSpeed.Steps"/>),
    /// slash runs until something needs the player (<see cref="RunUntil"/>), F6 cycles the calendar
    /// pace (1 hour of play = 1 day, 1 week, 1 month).
    /// </summary>
    public sealed class GameSpeedControls : MonoBehaviour
    {
        void Update()
        {
            // Outside any tick: where a multiplayer game's pause can be asked for.
            RunUntil.Flush();

            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (KeyInput.Pressed(KeyIds.Pause, keyboard))
            {
                GameSpeed.TogglePause();
            }

            if (KeyInput.Pressed(KeyIds.Faster, keyboard))
            {
                GameSpeed.Step(+1);
            }

            if (KeyInput.Pressed(KeyIds.Slower, keyboard))
            {
                GameSpeed.Step(-1);
            }

            // Run until something needs me (#635).
            if (KeyInput.Pressed(KeyIds.RunUntil, keyboard))
            {
                RunUntil.Toggle();
            }

            if (KeyInput.Pressed(KeyIds.CalendarPace, keyboard) && TryGetPace(out CalendarPace pace))
            {
                CommandQueue.Enqueue(new SetCalendarPaceCommand(GameCalendar.NextPace(pace)));
            }
        }

        static bool TryGetPace(out CalendarPace pace)
        {
            pace = GameCalendar.DefaultPace;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return false;
            }

            using EntityQuery query = world.EntityManager.CreateEntityQuery(typeof(SimClock));
            if (!query.TryGetSingleton(out SimClock clock))
            {
                return false;
            }

            pace = clock.Pace;
            return true;
        }
    }
}
