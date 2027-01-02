using System;
using System.Collections.Generic;
using GRC2.Core;
using GRC2.Helpers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>147차 감사에서 추가한 시험.</summary>
    public class ModReferenceScannerGuardsTests
    {
        [Fact]
        public void ModReferenceScanner_NullAssembly_DoesNotThrowAndIsUnreliable()
        {
            var result = ModReferenceScanner.Scan(null, _ => false);
            Assert.NotNull(result);
            Assert.False(result.IsReliable);
            Assert.Equal(0, result.ScannedMethods);
            Assert.Empty(result.Failures);
            Assert.Equal(1, result.UnknownErrors);

            var types = ModReferenceScanner.GetLoadableTypes(null, result);
            Assert.NotNull(types);
            Assert.Empty(types);
        }

        [Fact]
        public void UpdateResilienceTables_ExpectedPatchedMethods_TestedParameters_HookedBodies_AreOneToOne()
        {
            var expected = new HashSet<string>(GameCompatibility.ExpectedPatchedMethods, StringComparer.Ordinal);
            Assert.Equal(GameCompatibility.ExpectedPatchedMethodCount, GameCompatibility.ExpectedPatchedMethods.Length);
            Assert.Equal(GameCompatibility.ExpectedPatchedMethods.Length, expected.Count);

            var paramKeys = new HashSet<string>(GameMethodResolver.TestedParameters.Keys, StringComparer.Ordinal);
            var bodyKeys = new HashSet<string>(HookedMethodBodies.Tested.Keys, StringComparer.Ordinal);

            Assert.True(expected.SetEquals(paramKeys), "ExpectedPatchedMethods와 TestedParameters 키가 1:1로 일치해야 합니다.");
            Assert.True(expected.SetEquals(bodyKeys), "ExpectedPatchedMethods와 HookedMethodBodies.Tested 키가 1:1로 일치해야 합니다.");
        }

        [Fact]
        public void GameCompatibility_FieldContracts_HasNoDuplicates()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var duplicates = new List<string>();
            foreach (var c in GameCompatibility.FieldContracts)
            {
                string key = (c.Owner?.FullName ?? c.ToString()) + "::" + c.Name;
                if (!seen.Add(key))
                    duplicates.Add(key);
            }
            Assert.Empty(duplicates);
        }

        [Fact]
        public void GameCompatibility_ConstantContracts_HasNoDuplicates()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var duplicates = new List<string>();
            foreach (var c in GameCompatibility.ConstantContracts)
            {
                string key = c.ToString();
                if (!seen.Add(key))
                    duplicates.Add(key);
            }
            Assert.Empty(duplicates);
        }
    }
}
