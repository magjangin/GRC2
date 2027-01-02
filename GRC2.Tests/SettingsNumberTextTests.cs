using System;
using System.IO;
using System.Linq;
using System.Text;
using GRC2.Core;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 126차 감사(2026-12-12, v0.9.105): 설정 파일의 실수 값에 쉼표 소수점(<c>1,5</c>)이나 전각 숫자(<c>１．５</c>)를 적으면
    /// "숫자가 아님"으로 기본값을 쓰던 것(알려진_문제 H17). 쉼표 소수점 지역(독일어·프랑스어 등)과 일본어 입력기에서 자연스럽게 나오는 모양입니다.
    /// </summary>
    [Collection("ModLog 전역 상태")]   // CustomKeySettings 정적 값을 바꿈
    public class SettingsNumberTextTests
    {
        [Theory]
        [InlineData("1,5", "1.5")]
        [InlineData("１．５", "1.5")]
        [InlineData("１，５", "1.5")]
        [InlineData("－0.5", "-0.5")]
        [InlineData("−2", "-2")]
        [InlineData("＋3", "+3")]
        [InlineData("1,000.5", "1,000.5")]   // 쉼표와 마침표가 함께면 손대지 않음(읽기 실패 → 기본값·경고)
        [InlineData("1,2,3", "1,2,3")]       // 쉼표가 여럿이면 손대지 않음
        [InlineData("", "")]
        public void NormalizeNumberText_Cases(string raw, string expected)
        {
            Assert.Equal(expected, CustomKeySettings.NormalizeNumberText(raw));
        }

        /// <summary>바꿀 것이 없으면 새 문자열을 만들지 않습니다(설정을 읽을 때마다 불림).</summary>
        [Fact]
        public void NormalizeNumberText_NoChange_ReturnsSameInstance()
        {
            string raw = "0.8";
            Assert.Same(raw, CustomKeySettings.NormalizeNumberText(raw));
        }

        [Fact]
        public void ConfigFile_CommaAndFullWidthValues_AreRead()
        {
            string game = Path.Combine(Path.GetTempPath(), "grc2-126-" + Guid.NewGuid().ToString("N"));
            string folder = Path.Combine(game, "savecustomkey");
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(Path.Combine(folder, "config.txt"),
                    "NoteSway=１\nNoteSwayAmplitude=２５\nNoteSwaySpeed=1,5\nNoteSwayDampingTime=０．７\nNoteSpeedChaosMin=0,75\nNoteSpeedChaosMax=１，２\nVerboseLog=0\n",
                    new UTF8Encoding(false));

                CustomKeySettings.Initialize(game);

                Assert.True(CustomKeySettings.NoteSway);
                Assert.Equal(25f, CustomKeySettings.NoteSwayAmplitude);
                Assert.Equal(1.5f, CustomKeySettings.NoteSwaySpeed);
                Assert.Equal(0.7f, CustomKeySettings.NoteSwayDampingTime);
                Assert.Equal(0.75f, CustomKeySettings.NoteSpeedChaosMin);
                Assert.Equal(1.2f, CustomKeySettings.NoteSpeedChaosMax);
            }
            finally
            {
                // 다른 테스트에 영향이 없도록 기본 설정으로 되돌립니다.
                File.WriteAllText(Path.Combine(folder, "config.txt"), "VerboseLog=0\n", new UTF8Encoding(false));
                CustomKeySettings.Initialize(game);
                Directory.Delete(game, true);
            }
        }
    }
}
