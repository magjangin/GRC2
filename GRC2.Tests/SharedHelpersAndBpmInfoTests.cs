using System;
using System.IO;
using System.Reflection;
using GRC2.Core;
using GRC2.Parsers;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 181차 감사(2027-01-02): BGA 동기화 시작 예외 격리, 중복 정리/해석 통합, TextPatch·CollectBpmInfo 중복 제거,
    /// ModReferenceScanner 단계별 분리 및 미사용 IsCachedImageValid 제거 검증.
    /// </summary>
    public class SharedHelpersAndBpmInfoTests
    {
        private static string ReadModSource(params string[] parts)
        {
            string root = TestSourceHelper.FindRepoRoot();
            string[] full = new string[parts.Length + 2];
            full[0] = root;
            full[1] = "GRC2";
            Array.Copy(parts, 0, full, 2, parts.Length);
            return File.ReadAllText(Path.Combine(full));
        }

        [Fact]
        public void AlbumManager_ResolveArtistKey_PrefersCharacterAndFallsBackToArtist()
        {
            Assert.Null(AlbumManager.ResolveArtistKey(null));
            Assert.Null(AlbumManager.ResolveArtistKey(new AlbumInfo()));
            Assert.Equal("Morpho", AlbumManager.ResolveArtistKey(new AlbumInfo
            {
                SongInfo = new SongInfo { Character = "Morpho", Artist = "Someone" }
            }));
            Assert.Equal("Someone", AlbumManager.ResolveArtistKey(new AlbumInfo
            {
                SongInfo = new SongInfo { Character = "   ", Artist = "Someone" }
            }));
            Assert.Null(AlbumManager.ResolveArtistKey(new AlbumInfo
            {
                SongInfo = new SongInfo { Character = "", Artist = null }
            }));
        }

        [Fact]
        public void SongInfoParser_ParseText_ComposesNfdCreditAndFlagsNumericDifficultyList()
        {
            // NFD 한글("가") = U+1100 U+1161 -> NFC "가"
            string nfdArtist = "\u1100\u1161\u1102\u1161";
            var info = SongInfoParser.ParseText("artist = " + nfdArtist + "\ndifficulty = 10");
            Assert.Equal("가나", info.Artist);
            Assert.Single(info.Difficulties);
            Assert.Equal("10", info.Difficulties[0]);
            Assert.NotNull(info.IgnoredLines);
            Assert.Single(info.IgnoredLines);
        }

        [Fact]
        public void BgaBgmSyncManager_StartSync_ResetsStateIfCoroutineStartThrows()
        {
            string source = ReadModSource("Injectors", "BgaBgmSyncManager.cs");
            int start = source.IndexOf("public static void StartSync(", StringComparison.Ordinal);
            Assert.True(start >= 0);
            int end = source.IndexOf("private static AudioSource GetCurrentAudioSource(", start, StringComparison.Ordinal);
            Assert.True(end > start);

            string body = source.Substring(start, end - start);
            Assert.Contains("MelonCoroutines.Start(SyncCoroutine())", body, StringComparison.Ordinal);
            Assert.Contains("CleanupSyncCoroutineState();", body, StringComparison.Ordinal);
            Assert.Contains("catch (Exception ex)", body, StringComparison.Ordinal);
        }

        [Fact]
        public void CustomAssetManager_UsesSharedDestroySpriteAndTextureHelper()
        {
            string source = ReadModSource("Core", "CustomAssetManager.cs");
            Assert.Contains("private static void DestroySpriteAndTexture(Sprite sprite, Texture2D keepTexture = null)", source, StringComparison.Ordinal);
            Assert.Contains("DestroySpriteAndTexture(staleSprite);", source, StringComparison.Ordinal);
            Assert.Contains("DestroySpriteAndTexture(oldSprite, sprite.texture);", source, StringComparison.Ordinal);
        }

        [Fact]
        public void CustomBgmPlayer_AddToCache_ReusesEvictCachedClip()
        {
            string source = ReadModSource("Harmony", "CustomBgmPlayer.cs");
            int start = source.IndexOf("private static AudioClip AddToCache(", StringComparison.Ordinal);
            Assert.True(start >= 0);
            string body = source.Substring(start);
            Assert.Contains("EvictCachedClip(evictedPath);", body, StringComparison.Ordinal);
            Assert.DoesNotContain("DestroyClipSafely(evictedClip);", body, StringComparison.Ordinal);
        }

        [Fact]
        public void TextPatch_SetTextPrefix_DoesNotDuplicateOriginalTitleGuards()
        {
            string source = ReadModSource("Harmony", "TextPatch.cs");
            int start = source.IndexOf("string currentOriginalTitle = ResolveCurrentOriginalTitle();", StringComparison.Ordinal);
            Assert.True(start >= 0);
            int call = source.IndexOf("ReplaceOriginalTitleSafely(", start, StringComparison.Ordinal);
            Assert.True(call > start);
            string between = source.Substring(start, call - start);
            Assert.DoesNotContain("IndexOf(currentOriginalTitle", between, StringComparison.Ordinal);
        }

        [Fact]
        public void BmsParser_CollectBpmInfo_SkipsIndexRegexAfterBaseBpmMatch()
        {
            string source = ReadModSource("Parsers", "BmsParser.cs");
            int start = source.IndexOf("private static void CollectBpmInfo(", StringComparison.Ordinal);
            Assert.True(start >= 0);
            int indexRegex = source.IndexOf("var bpmMatch = BpmIndexRegex.Match(trimmed);", start, StringComparison.Ordinal);
            Assert.True(indexRegex > start);
            string baseBranch = source.Substring(start, indexRegex - start);
            Assert.Contains("continue;", baseBranch, StringComparison.Ordinal);
        }

        [Fact]
        public void ModReferenceScanner_ScanMethod_UsesDecomposedHelpers()
        {
            Type scanner = typeof(GRC2.Helpers.ModReferenceScanner);
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            Assert.NotNull(scanner.GetMethod("ValidateMethodSignature", flags));
            Assert.NotNull(scanner.GetMethod("ReadAndValidateMethodBody", flags));
            Assert.NotNull(scanner.GetMethod("GetGenericContext", flags));
        }

        [Fact]
        public void ArtworkImageFinder_DoesNotKeepUnusedIsCachedImageValid()
        {
            Assert.Null(typeof(ArtworkImageFinder).GetMethod("IsCachedImageValid", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static));
        }
    }
}
