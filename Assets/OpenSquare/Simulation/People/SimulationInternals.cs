using System.Runtime.CompilerServices;

// Members kept internal to the simulation, so the interface cannot write
// simulation state (#1016), are still open to commands, which run at a tick
// on every machine, and to edit-mode tests.
[assembly: InternalsVisibleTo("OpenSquare.Commands")]
[assembly: InternalsVisibleTo("OpenSquare.Tests.EditMode")]
