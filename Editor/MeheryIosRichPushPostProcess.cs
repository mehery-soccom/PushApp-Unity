#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;
using UnityEditor.iOS.Xcode.Extensions;
using UnityEngine;

namespace Mehery.Push.Editor
{
    /// <summary>
    /// Unity does not create notification app-extension targets. Without these
    /// .appex plugins, background/killed pushes cannot show images or action buttons.
    /// </summary>
    public static class MeheryIosRichPushPostProcess
    {
        const string ServiceName = "NotificationService";
        const string ContentName = "NotificationContent";

        [PostProcessBuild(999)]
        public static void OnPostProcess(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.iOS)
            {
                return;
            }

            var packageRoot = FindPackageRoot();
            if (string.IsNullOrEmpty(packageRoot))
            {
                Debug.LogWarning("[MeheryPush] package root not found; skip notification extensions");
                return;
            }

            var serviceSrcDir = Path.Combine(packageRoot, "Plugins/iOS/NotificationService");
            var contentSrcDir = Path.Combine(packageRoot, "Plugins/iOS/NotificationContent");
            if (!File.Exists(Path.Combine(serviceSrcDir, "NotificationService.m")) ||
                !File.Exists(Path.Combine(contentSrcDir, "NotificationViewController.m")))
            {
                Debug.LogWarning("[MeheryPush] notification extension sources missing; skip");
                return;
            }

            // Copy sources into the Xcode project tree (stable relative paths).
            var serviceProjDir = Path.Combine(pathToBuiltProject, "Libraries/pushapp.uge/Plugins/iOS/NotificationService");
            var contentProjDir = Path.Combine(pathToBuiltProject, "Libraries/pushapp.uge/Plugins/iOS/NotificationContent");
            Directory.CreateDirectory(serviceProjDir);
            Directory.CreateDirectory(contentProjDir);
            File.Copy(Path.Combine(serviceSrcDir, "NotificationService.m"), Path.Combine(serviceProjDir, "NotificationService.m"), true);
            File.Copy(Path.Combine(serviceSrcDir, "Info.plist"), Path.Combine(serviceProjDir, "Info.plist"), true);
            File.Copy(Path.Combine(contentSrcDir, "NotificationViewController.m"), Path.Combine(contentProjDir, "NotificationViewController.m"), true);
            File.Copy(Path.Combine(contentSrcDir, "Info.plist"), Path.Combine(contentProjDir, "Info.plist"), true);

            var pbxPath = PBXProject.GetPBXProjectPath(pathToBuiltProject);
            var project = new PBXProject();
            project.ReadFromFile(pbxPath);
            var mainTarget = project.GetUnityMainTargetGuid();
            var frameworkTarget = project.GetUnityFrameworkTargetGuid();
            var appBundle = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.iOS);

            // Do not compile extension sources into UnityFramework.
            RemoveSourceFromTarget(project, frameworkTarget, "NotificationService.m");
            RemoveSourceFromTarget(project, frameworkTarget, "NotificationViewController.m");

            EnsureAppExtension(
                project,
                mainTarget,
                ServiceName,
                appBundle + "." + ServiceName,
                "Libraries/pushapp.uge/Plugins/iOS/NotificationService/Info.plist",
                "Libraries/pushapp.uge/Plugins/iOS/NotificationService/NotificationService.m",
                pathToBuiltProject);

            EnsureAppExtension(
                project,
                mainTarget,
                ContentName,
                appBundle + "." + ContentName,
                "Libraries/pushapp.uge/Plugins/iOS/NotificationContent/Info.plist",
                "Libraries/pushapp.uge/Plugins/iOS/NotificationContent/NotificationViewController.m",
                pathToBuiltProject);

            project.WriteToFile(pbxPath);
            Debug.Log("[MeheryPush] added NotificationService + NotificationContent app extensions");
        }

        static void EnsureAppExtension(
            PBXProject project,
            string mainTarget,
            string name,
            string bundleId,
            string infoPlistRelative,
            string sourceRelative,
            string projectRoot)
        {
            string extTarget;
            try
            {
                extTarget = project.TargetGuidByName(name);
            }
            catch
            {
                extTarget = null;
            }

            if (string.IsNullOrEmpty(extTarget))
            {
                extTarget = project.AddAppExtension(mainTarget, name, bundleId, infoPlistRelative);
            }

            project.SetBuildProperty(extTarget, "PRODUCT_BUNDLE_IDENTIFIER", bundleId);
            project.SetBuildProperty(extTarget, "INFOPLIST_FILE", infoPlistRelative);
            project.SetBuildProperty(extTarget, "IPHONEOS_DEPLOYMENT_TARGET", "15.0");
            project.SetBuildProperty(extTarget, "TARGETED_DEVICE_FAMILY", "1,2");
            project.SetBuildProperty(extTarget, "GENERATE_INFOPLIST_FILE", "NO");
            project.SetBuildProperty(extTarget, "CLANG_ENABLE_OBJC_ARC", "YES");

            var srcGuid = project.AddFile(sourceRelative, sourceRelative);
            project.AddFileToBuild(extTarget, srcGuid);
            project.AddFrameworkToProject(extTarget, "UserNotifications.framework", false);
            project.AddFrameworkToProject(extTarget, "UIKit.framework", false);
            project.AddFrameworkToProject(extTarget, "Foundation.framework", false);
            if (name == ContentName)
            {
                project.AddFrameworkToProject(extTarget, "UserNotificationsUI.framework", false);
            }
            // AddAppExtension already embeds the .appex into the main target PlugIns folder.
        }

        static void RemoveSourceFromTarget(PBXProject project, string targetGuid, string fileName)
        {
            // Best-effort: Unity may have auto-added package .m files into UnityFramework.
            var sources = project.GetSourcesBuildPhaseByTarget(targetGuid);
            if (string.IsNullOrEmpty(sources))
            {
                return;
            }
            // PBXProject has no public remove-by-name API across all versions; leave as best-effort via GUID lookup.
            var guid = project.FindFileGuidByProjectPath("Libraries/pushapp.uge/Plugins/iOS/NotificationService/" + fileName);
            if (string.IsNullOrEmpty(guid))
            {
                guid = project.FindFileGuidByProjectPath("Libraries/pushapp.uge/Plugins/iOS/NotificationContent/" + fileName);
            }
            if (!string.IsNullOrEmpty(guid))
            {
                project.RemoveFileFromBuild(targetGuid, guid);
            }
        }

        static string FindPackageRoot()
        {
            // Package may live under Library/PackageCache or Packages/, or as an embedded local package.
            var dataPath = Application.dataPath;
            var candidates = new[]
            {
                Path.GetFullPath(Path.Combine(dataPath, "../Packages/pushapp.uge")),
                Path.GetFullPath(Path.Combine(dataPath, "../Packages/com.mehery.pushapp")),
            };
            foreach (var c in candidates)
            {
                if (File.Exists(Path.Combine(c, "package.json")))
                {
                    return c;
                }
            }

            // Local clone / development: walk up from this script's folder via asset database.
            var guids = AssetDatabase.FindAssets("MeheryIosRichPushPostProcess t:Script");
            foreach (var g in guids)
            {
                var scriptPath = AssetDatabase.GUIDToAssetPath(g);
                if (string.IsNullOrEmpty(scriptPath))
                {
                    continue;
                }
                var editorDir = Path.GetDirectoryName(Path.GetFullPath(scriptPath));
                var root = Path.GetFullPath(Path.Combine(editorDir, ".."));
                if (File.Exists(Path.Combine(root, "package.json")))
                {
                    return root;
                }
            }
            return null;
        }
    }
}
#endif
