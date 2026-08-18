using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Packages.Rider.Editor.Util;
using Rider.Editor.Util;
using UnityEngine;
#if UNITY_6000_5_OR_NEWER
using UnityEngine.Assemblies;
#endif
using Debug = UnityEngine.Debug;

namespace Packages.Rider.Editor
{
    internal class RiderInitializer
    {
      public void Initialize(string editorPath)
      {
        var assembly = EditorPluginInterop.EditorPluginAssembly;
        if (EditorPluginInterop.EditorPluginIsLoadedFromAssets(assembly))
        {
#if UNITY_6000_5_OR_NEWER
          var assemblyPath = assembly.GetLoadedAssemblyPath();
#else
          var assemblyPath = assembly.Location;
#endif
          Debug.LogError($"Please delete {assemblyPath}. Unity 2019.2+ loads it directly from Rider installation. To disable this, open Rider's settings, search and uncheck 'Automatically install and update Rider's Unity editor plugin'.");
          return;
        }
        
        if (assembly != null) // already loaded RIDER-92419
        {
          return;
        }
        
        // for debugging rider editor plugin
        if (RiderPathUtil.IsRiderDevEditor(editorPath))
        {
          LoadEditorPluginForDevEditor(editorPath);
        }
        else
        {
          var relPath = "../../plugins/rider-unity/EditorPlugin";
          if (SystemInfo.operatingSystemFamily == OperatingSystemFamily.MacOSX)
            relPath = "Contents/plugins/rider-unity/EditorPlugin";
          var baseDir = Path.Combine(editorPath, relPath);

          var dllFiles = Directory.GetFiles(baseDir, $"{EditorPluginInterop.EditorPluginAssemblyNamePrefix}*.dll", SearchOption.TopDirectoryOnly);
          var closestMatch = UnityVersionUtils.FindClosestMatch(EditorPluginInterop.EditorPluginAssemblyNamePrefix, UnityVersionUtils.UnityVersion, dllFiles);

          var dllFile = closestMatch != null
            ? new FileInfo(closestMatch)
            : new FileInfo(Path.Combine(baseDir, $"{EditorPluginInterop.EditorPluginAssemblyName}.dll"));

          if (!dllFile.Exists)
            dllFile = new FileInfo(Path.Combine(baseDir,
              $"{EditorPluginInterop.EditorPluginAssemblyNameFallback}.dll"));
          
          if (dllFile.Exists)
          {
            var bytes = File.ReadAllBytes(dllFile.FullName); 
#if UNITY_6000_5_OR_NEWER
            assembly = CurrentAssemblies.LoadFromBytes(bytes); // doesn't lock assembly on disk
#else
            assembly = AppDomain.CurrentDomain.Load(bytes); // doesn't lock assembly on disk
#endif
            if (PluginSettings.SelectedLoggingLevel >= LoggingLevel.TRACE)
              Debug.Log($"Rider EditorPlugin loaded from {dllFile.FullName}");
          
            EditorPluginInterop.InitEntryPoint(assembly);
          }
          else
          {
            Debug.Log($"Unable to find Rider EditorPlugin {dllFile.FullName} for Unity ");
          }
        }
      }

      private static void LoadEditorPluginForDevEditor(string editorPath)
      {
        var file = new FileInfo(editorPath);
        if (SystemInfo.operatingSystemFamily == OperatingSystemFamily.MacOSX)
          file = new FileInfo(Path.Combine(editorPath, "rider-dev.bat"));
        
        if (!file.Exists)
        {
          Debug.Log($"Unable to determine path to EditorPlugin from {file}");
          return;
        }
        var dllPath = File.ReadLines(file.FullName).FirstOrDefault();

        if (dllPath == null)
        {
          Debug.Log($"Unable to determine path to EditorPlugin from {file}");
          return;
        }

        var dllFile = new FileInfo(dllPath);

        if (!dllFile.Exists)
        {
          Debug.Log($"Unable to find Rider EditorPlugin {dllPath} for Unity ");
          return;
        }

#if UNITY_6000_5_OR_NEWER
        var assembly = CurrentAssemblies.LoadFromPath(dllFile.FullName);
#else
        var assembly = AppDomain.CurrentDomain.Load(AssemblyName.GetAssemblyName(dllFile.FullName));
#endif
        if (PluginSettings.SelectedLoggingLevel >= LoggingLevel.TRACE)
          Debug.Log($"Rider EditorPlugin loaded from {dllFile.FullName}");

        EditorPluginInterop.InitEntryPoint(assembly);
      }
    }
}
