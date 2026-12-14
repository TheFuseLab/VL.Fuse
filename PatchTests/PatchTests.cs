using System;
using NUnit.Framework;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using VL.TestFramework;

namespace Fuse.Tests
{
    [TestFixture]
    public class PatchTests
    {
        TestEnvironment testEnvironment;

        // Watch out: Don't use async Task here. NUnit keeps a synchronization context per async method,
        // subsequent calls to the session therefor fail with the exception that the context had been shut down.
        // See https://github.com/nunit/nunit/issues/3500
        [OneTimeSetUp]
        public void Setup()
        {
            var exe = Environment.GetEnvironmentVariable("VVVV_EXE")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "vvvv", "vvvv_gamma_7.1-win-x64", "vvvv.exe");
            var nugets = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "vvvv", "gamma", "nugets");
            testEnvironment = TestEnvironmentLoader.Load(exe, [Directory.GetParent(PackageRoot).FullName, nugets]);
        }

        [OneTimeTearDown]
        public void TearDown()
        {
            testEnvironment?.Dispose();
            testEnvironment = null;
        }

        // Discover only this checkout, even when other VL.Fuse versions are installed.
        private static readonly string PackageRoot =
            Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));

        public static IEnumerable<TestCaseData> NormalPatches()
        {
            var files = Directory.EnumerateFiles(PackageRoot, "*.vl")
                .Concat(Directory.EnumerateFiles(Path.Combine(PackageRoot, "vl"), "*.vl"))
                .Concat(Directory.EnumerateFiles(Path.Combine(PackageRoot, "help"), "*.vl", SearchOption.AllDirectories));

            foreach (var file in files.OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                var relative = Path.GetRelativePath(PackageRoot, file).Replace('\\', '/');
                var testCase = new TestCaseData(file).SetCategory("VL.Fuse").SetArgDisplayNames(relative);
                if (relative.Contains("Nodevember23"))
                    testCase.Ignore("Needs Fuse.SketchBook");
                yield return testCase;
            }
        }

        /// <summary>
        /// Checks if the document comes with compile time errors (e.g. red nodes). Doesn't actually run the patches.
        /// </summary>
        /// <param name="filePath"></param>
        [TestCaseSource(nameof(NormalPatches))]
        public async Task IsntRed(string filePath)
        {
            await testEnvironment.LoadAndTestAsync(filePath);
        }
    }
}
