using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace GroundingGame.EditorTools
{
    /// <summary>
    /// Builds a standalone player. Used as a smoke test: a build that launches, bakes its navmesh,
    /// constructs the whole HUD and opens a shift without throwing is meaningful proof the game
    /// actually runs, which compiling alone does not give you.
    /// </summary>
    public static class PlayerBuilder
    {
        private const string ScenePath = "Assets/Scenes/ColonyMarket.unity";

        [MenuItem("Tools/AI Grounding Game/Build Player (macOS)", false, 50)]
        public static void BuildMacMenu()
        {
            BuildMac("Build/Stall7.app");
        }

        public static void BuildFromCommandLine()
        {
            string target = ReadArg("-ggoutput") ?? "Build/Stall7.app";
            BuildMac(target);
        }

        private static void BuildMac(string outputPath)
        {
            // Unity parks the player loop when the window loses focus, which stalls the game while
            // anyone watches it next to something else, and makes an unattended capture run look
            // like a hang.
            PlayerSettings.runInBackground = true;

            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = outputPath,
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.Development
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            Debug.Log(string.Format(
                "[PlayerBuilder] {0} -> {1} ({2} errors, {3:0.0} MB)",
                summary.result,
                outputPath,
                summary.totalErrors,
                summary.totalSize / (1024f * 1024f)));

            if (summary.result != BuildResult.Succeeded)
            {
                EditorApplication.Exit(1);
            }
        }

        private static string ReadArg(string key)
        {
            string[] args = System.Environment.GetCommandLineArgs();

            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == key)
                {
                    return args[i + 1];
                }
            }

            return null;
        }
    }
}
