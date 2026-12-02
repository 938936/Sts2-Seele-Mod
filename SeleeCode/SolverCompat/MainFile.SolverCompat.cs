namespace Selee.SeleeCode;

// Implemented only when the CombatSolver reference exists at build time (see Selee.csproj).
// When the solver reference is absent this source file is compiled out together with the
// rest of SolverCompat and MainFile.OnSolverCompatReady stays an unimplemented partial
// method, which the compiler removes entirely.
public partial class MainFile
{
    static partial void OnSolverCompatReady()
        => SolverCompat.SolverCompatBootstrap.TryInstall();
}
