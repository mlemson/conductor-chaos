// Conductor Chaos — bouwt een development-build en draait LevelSmoke (alle diensten, zonder scherm).
// Menu: Tools > Conductor Chaos > QA > Level-rooktest. Zonder open Editor:
//   Unity.exe -batchmode -projectPath . -executeMethod LevelSmokeQA.RunBatch -quit -logFile work/LevelSmoke/editor.log
// Uitslag: work/LevelSmoke/smoke.log (regels 'LEVEL SMOKE PASS/FAIL ...' en 'LEVEL SMOKE DONE').
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using Debug = UnityEngine.Debug;

internal static class LevelSmokeQA
{
    private const string Directory = "work/LevelSmoke";

    [MenuItem("Tools/Conductor Chaos/QA/Level-rooktest (alle diensten)")]
    private static void RunFromMenu() => Run(false);

    [MenuItem("Tools/Conductor Chaos/QA/Level-rooktest met Modern Express")]
    private static void RunModernFromMenu() => Run(false, "-level-smoke-train Modern");

    // Extra spelerargumenten via LEVEL_SMOKE_ARGS, bv. "ServiceLevel03" of "-level-smoke-train Modern".
    public static void RunBatch() => EditorApplication.Exit(Run(true, System.Environment.GetEnvironmentVariable("LEVEL_SMOKE_ARGS") ?? "") ? 0 : 1);

    private static bool Run(bool wait, string extra = "")
    {
        string exe = Path.GetFullPath(Directory + "/ConductorChaos.exe");
        var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = exe,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.Development
        });
        Debug.Log("LEVEL SMOKE BUILD " + result.summary.result);
        if (result.summary.result != BuildResult.Succeeded) return false;
        string log = Path.GetFullPath(Directory + "/smoke.log");
        var process = Process.Start(new ProcessStartInfo(exe, $"-batchmode -nographics -level-smoke {extra} -logFile \"{log}\"")
            { UseShellExecute = false, CreateNoWindow = true });
        Debug.Log($"LEVEL SMOKE gestart; uitslag in {log}");
        if (!wait) return true;
        process.WaitForExit(45 * 60 * 1000);
        foreach (string line in File.ReadLines(log).Where(l => l.StartsWith("LEVEL SMOKE"))) Debug.Log(line);
        return process.HasExited && process.ExitCode == 0;
    }
}
