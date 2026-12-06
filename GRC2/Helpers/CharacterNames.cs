using System;
using System.Collections.Generic;

namespace GRC2.Helpers
{
    /// <summary>
    /// info.txt의 캐릭터/아티스트 표기(한글 별칭 포함)를 게임 <c>PCD.MainCharactor</c> enum 이름으로 통일합니다.
    /// 예전에는 <c>AlbumManager</c>와 <c>MusicScrollViewHooks</c>가 같은 표를 따로 갖고 있었습니다.
    /// </summary>
    public static class CharacterNames
    {
        private static readonly Dictionary<string, string> Aliases =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "르호", "Morpho" },
                { "모르포", "Morpho" },
                { "モルフォ", "Morpho" },
                { "Morpho", "Morpho" },
                // 2026-12-06(R20): "로로"가 빠져 있어 한글로 적으면 조용히 템플릿 곡 캐릭터가 됐습니다. 일본어 표기도 받습니다.
                { "로로", "Roro" },
                { "ロロ", "Roro" },
                { "Roro", "Roro" },
                { "룩시아", "Luxair" },
                { "ルクシア", "Luxair" },
                { "Luxair", "Luxair" }
            };

        /// <summary>정수로 읽히는 값인지(앞뒤 공백·부호 허용). 캐릭터 칸의 숫자는 enum 번호로 해석되면 안 됩니다.</summary>
        public static bool IsNumericToken(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return false;
            string trimmed = value.Trim();
            int start = trimmed[0] == '-' || trimmed[0] == '+' ? 1 : 0;
            if (start >= trimmed.Length)
                return false;
            for (int i = start; i < trimmed.Length; i++)
            {
                if (trimmed[i] < '0' || trimmed[i] > '9')
                    return false;
            }
            return true;
        }

        internal static IReadOnlyDictionary<string, string> KnownAliases => Aliases;

        /// <summary>
        /// 앞뒤 공백을 지우고 알려진 별칭이면 enum 이름으로 바꿉니다.
        /// 비어 있거나 공백뿐인 값은 그대로 돌려줍니다. 모르는 값은 공백만 지운 채 돌려줍니다.
        /// </summary>
        public static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return value;

            string trimmed = value.Trim();
            return Aliases.TryGetValue(trimmed, out string canonical) ? canonical : trimmed;
        }
    }
}
