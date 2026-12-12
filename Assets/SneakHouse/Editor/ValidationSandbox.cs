using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SneakHouse.EditorTools
{
    internal static class ValidationSandbox
    {
        internal static void Require()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Start validation in batch Edit Mode.");

            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            StringComparison comparison = Application.platform == RuntimePlatform.WindowsEditor
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!project.StartsWith(temp, comparison) || PlayerSettings.companyName != "SneakHouse Validation" ||
                PlayerSettings.productName != "Campaign Validation")
                throw new InvalidOperationException("Use a disposable project below the system temp directory with " +
                    "company SneakHouse Validation and product Campaign Validation. Source player data must remain untouched.");
        }
    }
}
