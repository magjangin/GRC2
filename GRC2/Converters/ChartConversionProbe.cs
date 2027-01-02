using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GRC2.Parsers;
using IntiCreates;
using IntiCreates.RythmGame.FairyMode;

namespace GRC2.Converters
{
    /// <summary>
    /// 실제 차트를 파싱·변환한 결과를 게임 타입 없이 요약합니다(2026-12-06, 22차 감사, 알려진_문제 R18).
    ///
    /// 노트 변환은 감사마다 손을 댔지만 인게임 플레이로 확인한 적이 거의 없습니다. 이 요약의 지문(<see cref="Summary.Fingerprint"/>)을
    /// 테스트가 실제 커스텀 곡 차트로 저장해 두고 비교하므로, 리팩터링이 변환 결과를 조금이라도 바꾸면 바로 실패합니다.
    /// GRC2.Tests는 Assembly-CSharp를 컴파일 때 참조하지 않으므로(<c>NoteCreateData</c>를 직접 못 씀) 이 도우미를 거칩니다.
    /// </summary>
    internal static class ChartConversionProbe
    {
        internal sealed class Summary
        {
            /// <summary>변환이 취소됐으면(null) false.</summary>
            public bool Converted;
            public int BmsNoteCount;
            public int NoteCount;
            /// <summary>noteTypeID 값별 개수("값:개수" 오름차순).</summary>
            public string TypeCounts;
            public int ConnectedCount;
            public int SimultaneousCount;
            public int LastFlagIndex = -1;
            public int LastFlagCount;
            public int FirstSample;
            public int LastSample;
            /// <summary>
            /// 모든 노트의 시각·종류·레인·방향·끝 노트 시각·턴 방향을 차례로 섞은 FNV-1a 해시.
            /// 턴 방향(<c>turnDireciton</c>)은 2026-12-06(29차 감사)에 넣었습니다. 그전에는 페어리 회전 방향이 바뀌어도 지문이 같았습니다.
            /// </summary>
            public ulong Checksum;
            /// <summary>페어리(시작) 노트의 턴 방향 이름을 순서대로 쉼표로 이은 것(테스트용).</summary>
            public string FairyTurns = "";
            /// <summary>게임에 넘기면 안 되는 상태(시각 역순, 0 이하 시각, 끝 노트 없는 홀드·페어리, 끝이 시작보다 이름 등).</summary>
            public readonly List<string> Violations = new List<string>();

            /// <summary>골든 파일에 적는 한 줄. 체크섬이 같으면 변환 결과가 같다고 봅니다.</summary>
            public string Fingerprint => string.Format(CultureInfo.InvariantCulture,
                "bms={0} notes={1} types={2} connected={3} simul={4} last={5} first={6} end={7} sum={8:x16}",
                BmsNoteCount, NoteCount, TypeCounts, ConnectedCount, SimultaneousCount, LastFlagIndex, FirstSample, LastSample, Checksum);
        }

        /// <summary>BMS 본문을 파싱하고 게임 노트로 변환해 요약합니다.</summary>
        internal static Summary Run(string bmsText)
        {
            return RunNotes(BmsParser.ParseBmsText(bmsText));
        }

        /// <summary>이미 파싱된(또는 테스트가 만든) 노트 목록을 변환해 요약합니다. 목록은 SceneDetector 캐시처럼 여러 번 넘길 수 있습니다.</summary>
        internal static Summary RunNotes(List<BmsNote> notes)
        {
            var summary = new Summary { BmsNoteCount = notes?.Count ?? 0 };
            var converted = BmsNoteConverter.ConvertBmsNotesToNoteCreateData(notes);
            if (converted == null)
                return summary;

            summary.Converted = true;
            Summarize(converted, summary);
            return summary;
        }

        private static void Summarize(FairyNoteEditorLoader.NoteCreateData[] notes, Summary summary)
        {
            const ulong FnvOffset = 14695981039346656037UL;
            ulong hash = FnvOffset;
            var typeCounts = new SortedDictionary<int, int>();
            var fairyTurns = new StringBuilder();
            summary.NoteCount = notes.Length;
            int previous = int.MinValue;

            for (int i = 0; i < notes.Length; i++)
                InspectNote(notes[i], i, summary, typeCounts, fairyTurns, ref previous, ref hash);

            if (notes.Length > 0)
            {
                summary.FirstSample = notes[0]?.perfectSample ?? 0;
                summary.LastSample = notes[notes.Length - 1]?.perfectSample ?? 0;
                if (summary.LastFlagCount != 1 || summary.LastFlagIndex != notes.Length - 1)
                    summary.Violations.Add($"isLast가 마지막 노트 하나에만 있어야 함(개수 {summary.LastFlagCount}, 위치 {summary.LastFlagIndex}/{notes.Length - 1})");
            }

            summary.TypeCounts = FormatTypeCounts(typeCounts);
            summary.FairyTurns = fairyTurns.ToString();
            summary.Checksum = hash;
        }

        private static void MixFnv(ref ulong hash, int value)
        {
            const ulong FnvPrime = 1099511628211UL;
            unchecked
            {
                for (int b = 0; b < 4; b++)
                {
                    hash ^= (byte)(value >> (8 * b));
                    hash *= FnvPrime;
                }
            }
        }

        private static void InspectNote(
            FairyNoteEditorLoader.NoteCreateData note,
            int index,
            Summary summary,
            SortedDictionary<int, int> typeCounts,
            StringBuilder fairyTurns,
            ref int previous,
            ref ulong hash)
        {
            if (note == null)
            {
                summary.Violations.Add($"{index}번 노트가 null");
                return;
            }

            int type = (int)note.noteTypeID;
            typeCounts.TryGetValue(type, out int count);
            typeCounts[type] = count + 1;

            var end = note.connectNodeDataArray != null && note.connectNodeDataArray.Length > 0 ? note.connectNodeDataArray[0] : null;
            ValidateNote(note, end, index, summary, ref previous);

            if (end != null)
                summary.ConnectedCount++;
            if (note.simultaneouslyNote != null)
                summary.SimultaneousCount++;
            if (note.isLast)
            {
                summary.LastFlagCount++;
                summary.LastFlagIndex = index;
            }

            MixNoteIntoHash(ref hash, note, type, end);
            if (note.noteTypeID == NoteTypeId.Fairy)
            {
                if (fairyTurns.Length > 0) fairyTurns.Append(',');
                fairyTurns.Append(note.turnDireciton.ToString());
            }
        }

        private static void ValidateNote(
            FairyNoteEditorLoader.NoteCreateData note,
            FairyNoteEditorLoader.NoteCreateData end,
            int index,
            Summary summary,
            ref int previous)
        {
            if (note.perfectSample <= 0)
                summary.Violations.Add($"{index}번 노트 시각이 0 이하({note.perfectSample})");
            if (note.perfectSample < previous)
                summary.Violations.Add($"{index}번 노트 시각이 앞 노트보다 이름({note.perfectSample} < {previous})");
            previous = note.perfectSample;

            bool needsEnd = note.noteTypeID == NoteTypeId.Hold || note.noteTypeID == NoteTypeId.Fairy;
            if (end != null)
            {
                if (end.perfectSample < note.perfectSample)
                    summary.Violations.Add($"{index}번 노트의 끝({end.perfectSample})이 시작({note.perfectSample})보다 이름");
            }
            else if (needsEnd)
            {
                summary.Violations.Add($"{index}번 {note.noteTypeID} 노트에 끝 노트가 없음(게임이 createAllNote에서 NRE)");
            }
        }

        private static void MixNoteIntoHash(
            ref ulong hash,
            FairyNoteEditorLoader.NoteCreateData note,
            int type,
            FairyNoteEditorLoader.NoteCreateData end)
        {
            MixFnv(ref hash, note.perfectSample);
            MixFnv(ref hash, type);
            MixFnv(ref hash, (int)note.laneLeftRightID);
            MixFnv(ref hash, (int)note.subLaneID);
            MixFnv(ref hash, (int)note.directionIndex);
            MixFnv(ref hash, end != null ? end.perfectSample : -1);
            MixFnv(ref hash, (int)note.turnDireciton);
        }

        private static string FormatTypeCounts(SortedDictionary<int, int> typeCounts)
        {
            var sb = new StringBuilder();
            foreach (var pair in typeCounts)
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(pair.Key.ToString(CultureInfo.InvariantCulture)).Append(':').Append(pair.Value.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }
    }
}
