using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor.Compilation;

namespace Packages.Rider.Editor.Tests
{
    namespace SolutionGeneration
    {
#if UNITY_6000_5_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] 
#endif
        class Synchronization : ProjectGenerationTestBase
        {
            [Test]
            public void EmptyProject_WhenSynced_ShouldNotGenerateSolutionFile()
            {
                var synchronizer = m_Builder.WithAssemblies(new Assembly[0]).Build();

                synchronizer.Sync();

                Assert.False(m_Builder.ReadFile(synchronizer.SolutionFile()).Contains("Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\")"), "Should not create project entry with no assemblies.");
            }

            [Test]
            public void NoSolution_WhenSynced_CreatesSolutionFile()
            {
                var synchronizer = m_Builder.Build();

                Assert.False(m_Builder.FileExists(synchronizer.SolutionFile()), "Should not create solution file before we call sync.");

                synchronizer.Sync();

                Assert.True(m_Builder.FileExists(synchronizer.SolutionFile()), "Should create solution file.");
            }

            [Test]
            public void WhenSynced_ThenDeleted_SolutionFileDoesNotExist()
            {
                var synchronizer = m_Builder.Build();

                synchronizer.Sync();
                m_Builder.DeleteFile(synchronizer.SolutionFile());

                Assert.False(m_Builder.FileExists(synchronizer.SolutionFile()), "Synchronizer should sync state with file system, after file has been deleted.");
            }

            [Test]
            public void ContentWithoutChanges_WhenSynced_DoesNotReSync()
            {
                var synchronizer = m_Builder.Build();

                synchronizer.Sync();
                Assert.AreEqual(2, m_Builder.WriteTimes); // Once for csproj and once for solution

                synchronizer.Sync();
                Assert.AreEqual(2, m_Builder.WriteTimes, "When content doesn't change we shouldn't re-sync");
            }

            [Test]
            public void AssemblyChanged_AfterSync_PerformsReSync()
            {
                var synchronizer = m_Builder.Build();

                synchronizer.Sync();
                Assert.AreEqual(2, m_Builder.WriteTimes); // Once for csproj and once for solution

                m_Builder.WithAssemblies(new[] { new Assembly("Another", "path/to/Assembly.dll", new[] { "file.cs" }, new string[0], new Assembly[0], new string[0], AssemblyFlags.None) });

                synchronizer.Sync();
                Assert.AreEqual(4, m_Builder.WriteTimes, "Should re-sync the solution file and the ");
            }

            [Test]
            public void EmptySolutionFile_WhenSynced_OverwritesTheFile()
            {
                var synchronizer = m_Builder.Build();

                // Pre-seed solution file with empty property section
                var solutionText = "Microsoft Visual Studio Solution File, Format Version 10.00\n# Visual Studio 2008\nGlobal\nEndGlobal";
                m_Builder.WithSolutionText(solutionText);

                synchronizer.Sync();

                Assert.AreNotEqual(solutionText, m_Builder.ReadFile(synchronizer.SolutionFile()), "Should rewrite solution text");
            }

            [TestCase("asmref")]
            [TestCase("asmdef")]
            public void AfterSync_WillResync_WhenReimportWithSpecialFileExtensions(string reimportedFile)
            {
                var synchronizer = m_Builder.Build();

                Assert.True(synchronizer.SyncIfNeeded(new string[0], new[] { $"reimport.{reimportedFile}" }), "Before sync has been called, we should allow SyncIfNeeded");

                synchronizer.Sync();

                Assert.IsTrue(synchronizer.SyncIfNeeded(new string[0], new[] { $"reimport.{reimportedFile}" }));
            }

            [Test]
            public void AfterSync_WontResync_WhenReimportWithoutSpecialFileExtensions()
            {
                var synchronizer = m_Builder.Build();

                synchronizer.Sync();

                Assert.IsFalse(synchronizer.SyncIfNeeded(new string[0], new[] { "ShouldNotSync.txt" }));
            }

            [Test]
            public void AfterSync_WontReimport_WithoutSpecificAffectedFileExtension()
            {
                var synchronizer = m_Builder.Build();

                synchronizer.Sync();

                Assert.IsFalse(synchronizer.SyncIfNeeded(new[] { "reimport.random" }, new string[0]));
            }

            [Test]
            public void AfterSync_WillResync_IfExtensionIsInProjectSupportedExtension()
            {
                var synchronizer = m_Builder.Build();
                synchronizer.Sync();
                m_Builder.WithProjectSupportedExtensions(new[] { "random" });
                Assert.IsTrue(synchronizer.SyncIfNeeded(new[] { "reimport.random" }, new string[0]));
            }

            [Test, TestCaseSource(nameof(s_ExtensionsRequireReSync))]
            public void AfterSync_WillResync_WhenAffectedFileTypes(string fileExtension)
            {
                var synchronizer = m_Builder.Build();

                Assert.True(synchronizer.SyncIfNeeded(new[] { $"reimport.{fileExtension}" }, new string[0]), "Before sync has been called, we should allow SyncIfNeeded");

                synchronizer.Sync();

                Assert.IsTrue(synchronizer.SyncIfNeeded(new[] { $"reimport.{fileExtension}" }, new string[0]));
            }

            static string[] s_ExtensionsRequireReSync =
            {
                "dll", "asmdef", "cs", "uxml", "uss", "shader", "compute", "cginc", "hlsl", "glslinc", "template", "raytrace"
            };
        }

        class MSBuildCompilationPipeline : ProjectGenerationTestBase
        {
            static Assembly CreateAssembly(string name)
            {
                return new Assembly(name, $"path/to/{name}.dll", new[] { "file.cs" }, new string[0], new Assembly[0], new string[0], AssemblyFlags.None);
            }

            [Test]
            public void NoSolution_WhenSynced_DoesNotWriteAnyFile()
            {
                var assembly = CreateAssembly("Test");
                var synchronizer = m_Builder.WithAssembly(assembly).WithMSBuildCompilationPipeline().Build();

                synchronizer.Sync();

                Assert.AreEqual(0, m_Builder.WriteTimes, "Should not write project files when the MSBuild compilation pipeline is enabled.");
                Assert.False(m_Builder.FileExists(synchronizer.SolutionFile()), "Should not create solution file.");
                Assert.False(m_Builder.FileExists(SynchronizerBuilder.ProjectFilePath(assembly)), "Should not create project file.");
            }

            [TestCase(false)]
            [TestCase(true)]
            public void PreviouslyGeneratedFiles_WhenSynced_AreDeleted(bool useLegacyStyleProject)
            {
                var first = CreateAssembly("First");
                var second = CreateAssembly("Second");
                if (useLegacyStyleProject)
                    m_Builder.WithLegacyStyleProject();
                var synchronizer = m_Builder.WithAssemblies(new[] { first, second }).Build();
                synchronizer.Sync();
                Assert.True(m_Builder.FileExists(synchronizer.SolutionFile()), "Precondition: solution file should be generated.");
                Assert.True(m_Builder.FileExists(SynchronizerBuilder.ProjectFilePath(first)), "Precondition: first project file should be generated.");
                Assert.True(m_Builder.FileExists(SynchronizerBuilder.ProjectFilePath(second)), "Precondition: second project file should be generated.");

                m_Builder.WithMSBuildCompilationPipeline();
                synchronizer.Sync();

                Assert.False(m_Builder.FileExists(synchronizer.SolutionFile()), "Should delete the previously generated solution file.");
                Assert.False(m_Builder.FileExists(SynchronizerBuilder.ProjectFilePath(first)), "Should delete the first previously generated project file.");
                Assert.False(m_Builder.FileExists(SynchronizerBuilder.ProjectFilePath(second)), "Should delete the second previously generated project file.");
            }

            [Test]
            public void PreviouslyGeneratedFiles_WhenSynced_KeepsFilesNotListedInSolution()
            {
                var assembly = CreateAssembly("Test");
                var synchronizer = m_Builder.WithAssembly(assembly).Build();
                synchronizer.Sync();
                var unlistedProjectFile = Path.Combine(SynchronizerBuilder.ProjectDirectory, "Unlisted.csproj");
                var msBuildProjectFile = Path.Combine(SynchronizerBuilder.ProjectDirectory, "Test.gen.csproj");
                var msBuildSolutionFile = Path.ChangeExtension(synchronizer.SolutionFile(), ".slnx");
                m_Builder
                    .WithFile(unlistedProjectFile, "<Project />")
                    .WithFile(msBuildProjectFile, "<Project />")
                    .WithFile(msBuildSolutionFile, "<Solution />");

                m_Builder.WithMSBuildCompilationPipeline();
                synchronizer.Sync();

                Assert.False(m_Builder.FileExists(SynchronizerBuilder.ProjectFilePath(assembly)), "Should delete the previously generated project file.");
                Assert.True(m_Builder.FileExists(unlistedProjectFile), "Should keep a project file that is not listed in the solution.");
                Assert.True(m_Builder.FileExists(msBuildProjectFile), "Should keep the project file generated by the MSBuild compilation pipeline.");
                Assert.True(m_Builder.FileExists(msBuildSolutionFile), "Should keep the solution file generated by the MSBuild compilation pipeline.");
            }
        }

        class Format : ProjectGenerationTestBase
        {
            [Test]
            public void DefaultSyncSettings_WhenSynced_CreatesSolutionFileFromDefaultTemplate()
            {
                var solutionGUID = "FAE04EC0-301F-11D3-BF4B-00C04F79EFBC";
                var synchronizer = m_Builder
                    .Build();

                // solutionguid, solutionname, projectguid
                var solutionExpected = string.Join(Environment.NewLine, new[]
                {
                    @"",
                    @"Microsoft Visual Studio Solution File, Format Version 11.00",
                    @"# Visual Studio 2010",
                    @"Project(""{{{0}}}"") = ""{1}"", ""{1}.csproj"", ""{{2c24a770-9be1-a718-c8a6-8cab2edf7848}}""",
                    @"EndProject",
                    @"Global",
                    @"    GlobalSection(SolutionConfigurationPlatforms) = preSolution",
                    @"        Debug|Any CPU = Debug|Any CPU",
                    @"    EndGlobalSection",
                    @"    GlobalSection(ProjectConfigurationPlatforms) = postSolution",
                    @"        {{2c24a770-9be1-a718-c8a6-8cab2edf7848}}.Debug|Any CPU.ActiveCfg = Debug|Any CPU",
                    @"        {{2c24a770-9be1-a718-c8a6-8cab2edf7848}}.Debug|Any CPU.Build.0 = Debug|Any CPU",
                    @"    EndGlobalSection",
                    @"    GlobalSection(SolutionProperties) = preSolution",
                    @"        HideSolutionNode = FALSE",
                    @"    EndGlobalSection",
                    @"EndGlobal",
                    @""
                }).Replace("    ", "\t");

                var solutionTemplate = string.Format(
                    solutionExpected,
                    solutionGUID,
                    m_Builder.Assembly.name);

                synchronizer.Sync();

                Assert.AreEqual(solutionTemplate, m_Builder.ReadFile(synchronizer.SolutionFile()));
            }
        }
    }
}
