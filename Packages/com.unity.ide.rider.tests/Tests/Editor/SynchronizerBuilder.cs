using System;
using System.IO;
using System.Linq;
using Moq;
using Packages.Rider.Editor.ProjectGeneration;
using Packages.Rider.Editor.Util;
using UnityEditor;
using UnityEditor.Compilation;

namespace Packages.Rider.Editor.Tests
{
#if UNITY_6000_5_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] 
#endif
    public class SynchronizerBuilder
    {
        class BuilderError : Exception
        {
            public BuilderError(string message)
                : base(message) { }
        }

        IGenerator m_Synchronizer;
        bool m_useSdkStyleProject;
        // Off by default so generation tests also run when the package is compiled by MSBuild (UUM-162887)
        bool m_IsMSBuildCompilationPipelineEnabled;
        Mock<IAssemblyNameProvider> m_AssemblyProvider = new Mock<IAssemblyNameProvider>();
        public static string ProjectDirectory = Path.GetFullPath("/FullPath/Example");

        MockFileIO m_FileIoMock = new MockFileIO();

        public string ReadFile(string fileName) => m_FileIoMock.ReadAllText(fileName);
        public static string ProjectFilePath(Assembly assembly) => Path.Combine(ProjectDirectory, $"{assembly.name}.csproj").NormalizePath();
        public string ReadProjectFile(Assembly assembly) => ReadFile(ProjectFilePath(assembly));
        public bool FileExists(string fileName) => m_FileIoMock.Exists(fileName);
        public void DeleteFile(string fileName) => m_FileIoMock.DeleteFile(fileName);
        public int WriteTimes => m_FileIoMock.WriteTimes;
        public int ReadTimes => m_FileIoMock.ReadTimes;

        public Assembly Assembly
        {
            get
            {
                if (m_Assemblies.Length > 0)
                {
                    return m_Assemblies[0];
                }

                throw new BuilderError("An empty list of assemblies has been populated, and then the first assembly was requested.");
            }
        }

        Assembly[] m_Assemblies;

        public SynchronizerBuilder()
        {
            m_useSdkStyleProject = true;
            WithAssemblyData();
            m_AssemblyProvider.Setup(x => x.GetProjectName("Assembly-CSharp", It.IsAny<string[]>())).Returns("Assembly-CSharp");
        }

        internal IGenerator Build()
        {
            ProjectGeneration.ProjectGeneration synchronizer = m_useSdkStyleProject
                ? new SdkStyleProjectGeneration(ProjectDirectory, m_AssemblyProvider.Object, m_FileIoMock, new GUIDProvider())
                : new LegacyStyleProjectGeneration(ProjectDirectory, m_AssemblyProvider.Object, m_FileIoMock, new GUIDProvider());
            synchronizer.IsMSBuildCompilationPipelineEnabled = m_IsMSBuildCompilationPipelineEnabled;
            return m_Synchronizer = synchronizer;
        }

        public SynchronizerBuilder WithLegacyStyleProject()
        {
            m_useSdkStyleProject = false;
            return this;
        }

        public SynchronizerBuilder WithMSBuildCompilationPipeline(bool enabled = true)
        {
            m_IsMSBuildCompilationPipelineEnabled = enabled;
            if (m_Synchronizer is ProjectGeneration.ProjectGeneration synchronizer)
            {
                synchronizer.IsMSBuildCompilationPipelineEnabled = enabled;
            }
            return this;
        }

        public SynchronizerBuilder WithSolutionText(string solutionText)
        {
            if (m_Synchronizer == null)
            {
                throw new BuilderError("You need to call Build() before calling this method.");
            }

            m_FileIoMock.WriteAllText(m_Synchronizer.SolutionFile(), solutionText);
            return this;
        }

        public SynchronizerBuilder WithFile(string fileName, string content)
        {
            m_FileIoMock.WriteAllText(fileName, content);
            return this;
        }

        public SynchronizerBuilder WithAssemblies(Assembly[] assemblies)
        {
            m_Assemblies = assemblies;
            m_AssemblyProvider.Setup(x => x.GetAllAssemblies()).Returns(m_Assemblies);
            foreach (var assembly in assemblies)
            {
                m_AssemblyProvider.Setup(x => x.GetProjectName(assembly.name, assembly.defines)).Returns(assembly.name);
                m_AssemblyProvider.Setup(x => x.GetNamedAssembly(assembly.name)).Returns(assembly);
            }
            return this;
        }

        public SynchronizerBuilder WithAssemblyData
        (string[] files = null,
            string[] defines = null,
            Assembly[] assemblyReferences = null,
            string[] compiledAssemblyReferences = null,
            ScriptCompilerOptions options = null,
            string rootNamespace = "")
        {
            // ReSharper disable once ConvertToNullCoalescingCompoundAssignment
            options = options ?? new ScriptCompilerOptions();
            Assembly assembly = CreateAssembly(
                "Test",
                "some/path/file.dll",
                files ?? new[] {"test.cs"},
                defines ?? new string[0],
                assemblyReferences ?? new Assembly[0],
                compiledAssemblyReferences ?? new string[0],
                AssemblyFlags.None,
                options,
                rootNamespace
            );

            var builder = WithAssemblies(new []{assembly}.Concat(assembly.assemblyReferences).ToArray());
            foreach (var assemblyReference in assembly.assemblyReferences)
            {
                builder.WithNameForDefines(assemblyReference.defines, assemblyReference.name, assemblyReference.name);
            }

            return builder;
        }

#if UNITY_2020_2_OR_NEWER
        private Assembly CreateAssembly(string name, string path, string[] files, string[] defines, Assembly[] assemblyReferences, string[] compiledAssemblyReferences, AssemblyFlags flags, ScriptCompilerOptions options, string rootNamespace)
        {
            return new Assembly(name, path, files, defines, assemblyReferences, compiledAssemblyReferences, flags, options, rootNamespace);
        }
#else
        private Assembly CreateAssembly(string name, string path, string[] files, string[] defines, Assembly[] assemblyReferences, string[] compiledAssemblyReferences, AssemblyFlags flags, ScriptCompilerOptions options, string rootNamespace)
        {
            return new Assembly(name, path, files, defines, assemblyReferences, compiledAssemblyReferences, flags, options);
        }
#endif

        public SynchronizerBuilder WithAssembly(Assembly assembly)
        {
            return WithAssemblies(new[] { assembly });
        }

        public SynchronizerBuilder WithAssetFiles(string[] files)
        {
            m_AssemblyProvider.Setup(x => x.GetAllAssetPaths()).Returns(files);
            return this;
        }

#if UNITY_2020_2_OR_NEWER
        public SynchronizerBuilder WithRoslynAnalyzerRulesetPath(string roslynAnalyzerRuleSetPath)
        {
            foreach (var assembly in m_Assemblies)
            {
                assembly.compilerOptions.RoslynAnalyzerRulesetPath = roslynAnalyzerRuleSetPath;
            }
            return this;
        }

        public SynchronizerBuilder WithRoslynAnalyzers(string[] roslynAnalyzerDllPaths)
        {
#if !ROSLYN_ANALYZER_FIX
            m_AssemblyProvider.Setup(x => x.GetRoslynAnalyzerPaths()).Returns(roslynAnalyzerDllPaths);
#else
            foreach (var assembly in m_Assemblies)
            {
                assembly.compilerOptions.RoslynAnalyzerDllPaths = roslynAnalyzerDllPaths;
            }
#endif
            return this;
        }
#endif

        public SynchronizerBuilder AssignFilesToAssembly(string[] files, Assembly assembly)
        {
            m_AssemblyProvider.Setup(x => x.GetAssemblyNameFromScriptPath(It.Is<string>(file => files.Contains(file.Substring(0, file.Length - ".cs".Length))))).Returns(assembly.name);
            return this;
        }

        public SynchronizerBuilder WithResponseFileData(Assembly assembly, string responseFile, string[] defines = null, string[] errors = null, string[] fullPathReferences = null, string[] otherArguments = null, bool _unsafe = false)
        {
            assembly.compilerOptions.ResponseFiles = new[] { responseFile };
            m_AssemblyProvider.Setup(x => x.ParseResponseFile(responseFile, ProjectDirectory.NormalizePath(), It.IsAny<ApiCompatibilityLevel>())).Returns(new ResponseFileData
            {
                Defines = defines ?? new string[0],
                Errors = errors ?? new string[0],
                FullPathReferences = fullPathReferences ?? new string[0],
                OtherArguments = otherArguments ?? new string[0],
                Unsafe = _unsafe,
            });
            return this;
        }

        public SynchronizerBuilder WithPackageInfo(string assetPath)
        {
            m_AssemblyProvider.Setup(x => x.GetPackageInfoForAssetPath(assetPath)).Returns(default(UnityEditor.PackageManager.PackageInfo));
            return this;
        }

        public SynchronizerBuilder WithPackageAsset(string assetPath, bool isInternalPackageAsset)
        {
            m_AssemblyProvider.Setup(x => x.IsInternalizedPackagePath(assetPath)).Returns(isInternalPackageAsset);
            return this;
        }

        public SynchronizerBuilder WithProjectSupportedExtensions(string[] extensions)
        {
            m_AssemblyProvider.Setup(x => x.ProjectSupportedExtensions).Returns(extensions);
            return this;
        }

        public SynchronizerBuilder WithNameForDefines(string[] defines, string assemblyName, string resAssemblyName)
        {
            m_AssemblyProvider.Setup(x => x.GetProjectName(assemblyName, defines)).Returns(resAssemblyName);
            return this;
        }
    }
}
