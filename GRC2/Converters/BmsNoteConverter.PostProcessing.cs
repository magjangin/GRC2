using System;
using System.Collections.Generic;
using IntiCreates;
using IntiCreates.RythmGame.FairyMode;

namespace GRC2.Converters
{
    using NoteCreateData = FairyNoteEditorLoader.NoteCreateData;

    public static partial class BmsNoteConverter
    {
        /// <summary>
        /// 원본 로더(FairyNoteEditorLoader.loadFairyNoteDatasJsonToArray)의 후처리를 같은 순서와 조건으로 옮깁니다(H15).
        /// 1) perfectSample 순 정렬, 2) 동시 노트 연결, 3) 근접 플래그, 4) 배열 마지막 원소에 isLast.
        /// 부스트(Boost_ButForSystem)와 isCritical은 BMS로 표현할 수 없어 옮기지 않습니다.
        /// 주의: 근접 플래그(isNearByFrontFlick4TapOrHold, isNearByFrontSlideEnd4Flick)는 판정 후보 창을 바꿉니다. 게임에서 판정을 확인한 뒤 머지하세요.
        /// </summary>
        internal static void ApplyLoaderPostProcessing(List<NoteCreateData> noteList)
        {
            if (noteList == null || noteList.Count == 0)
                return;

            // 원본은 OrderBy(안정 정렬)를 씁니다. 같은 시각의 노트 순서가 같아야 isLast가 같은 노트에 붙습니다.
            // StableSort.SortInPlace는 이미 정렬돼 있으면 할당 0으로 통과합니다(P36).
            int write = 0;
            for (int read = 0; read < noteList.Count; read++)
            {
                var item = noteList[read];
                if (item != null)
                    noteList[write++] = item;
            }
            if (write < noteList.Count)
                noteList.RemoveRange(write, noteList.Count - write);
            if (noteList.Count == 0)
                return;
            Helpers.StableSort.SortInPlace(noteList, CompareBySample);

            CollectFlickAndFairyMetadata(noteList, out int maxFlickSample, out var flickSamples, out var sortedFairyEndSamples);
            BuildSimultaneousBuckets(noteList, out var notesBySample, out var holdsByEndSample);

            for (int i = 0; i < noteList.Count; i++)
            {
                var note4 = noteList[i];
                // 원본: flag는 이 노트를 처리하기 시작할 때 동시 노트 연결이 없었는지를 봅니다.
                bool flag = note4.simultaneouslyNote == null;
                ApplyProximityFlags(note4, maxFlickSample, flickSamples, sortedFairyEndSamples);

                // 동시 노트 연결은 perfectSample / 홀드 끝 perfectSample이 정확히 일치하는 후보만 버킷에서 조회해 O(N)으로 처리합니다(P36).
                if (flag)
                {
                    LinkSimultaneousFromBuckets(note4, noteList, notesBySample, holdsByEndSample, note4.perfectSample, skipAlreadyVisitedByStart: false);

                    if (note4.noteTypeID == NoteTypeId.Hold)
                    {
                        var end4 = FirstConnectNode(note4);
                        if (end4 != null && end4.perfectSample != note4.perfectSample)
                            LinkSimultaneousFromBuckets(note4, noteList, notesBySample, holdsByEndSample, end4.perfectSample, skipAlreadyVisitedByStart: true);
                    }
                }
            }

            // 원본은 정렬된 배열의 마지막 원소(최상위 노트)에 isLast를 붙입니다.
            noteList[noteList.Count - 1].isLast = true;
        }

        private static void BuildSimultaneousBuckets(
            List<NoteCreateData> notes,
            out Dictionary<int, List<int>> notesBySample,
            out Dictionary<int, List<int>> holdsByEndSample)
        {
            notesBySample = new Dictionary<int, List<int>>(notes.Count);
            holdsByEndSample = new Dictionary<int, List<int>>();

            for (int i = 0; i < notes.Count; i++)
            {
                var note = notes[i];
                if (!notesBySample.TryGetValue(note.perfectSample, out var list))
                {
                    list = new List<int>(2);
                    notesBySample[note.perfectSample] = list;
                }
                list.Add(i);

                if (note.noteTypeID == NoteTypeId.Hold)
                {
                    var end = FirstConnectNode(note);
                    if (end != null)
                    {
                        if (!holdsByEndSample.TryGetValue(end.perfectSample, out var endList))
                        {
                            endList = new List<int>(2);
                            holdsByEndSample[end.perfectSample] = endList;
                        }
                        endList.Add(i);
                    }
                }
            }
        }

        /// <summary>두 인덱스 오름차순 버킷을 원래 배열 순서대로 병합 순회하며 동시 노트를 연결합니다.</summary>
        private static void LinkSimultaneousFromBuckets(
            NoteCreateData note4,
            List<NoteCreateData> notes,
            Dictionary<int, List<int>> notesBySample,
            Dictionary<int, List<int>> holdsByEndSample,
            int sample,
            bool skipAlreadyVisitedByStart)
        {
            notesBySample.TryGetValue(sample, out var byStart);
            holdsByEndSample.TryGetValue(sample, out var byEnd);

            int a = 0, b = 0;
            int aCount = byStart != null ? byStart.Count : 0;
            int bCount = byEnd != null ? byEnd.Count : 0;

            while (a < aCount || b < bCount)
            {
                int idx;
                if (a < aCount && (b >= bCount || byStart[a] < byEnd[b]))
                {
                    idx = byStart[a++];
                }
                else if (b < bCount && (a >= aCount || byEnd[b] < byStart[a]))
                {
                    idx = byEnd[b++];
                }
                else
                {
                    idx = byStart[a++];
                    b++;
                }

                var note5 = notes[idx];
                if (note4.laneLeftRightID == note5.laneLeftRightID)
                    continue;

                if (skipAlreadyVisitedByStart)
                {
                    if (note5.perfectSample == note4.perfectSample)
                        continue;
                    if (note5.noteTypeID == NoteTypeId.Hold)
                    {
                        var end5 = FirstConnectNode(note5);
                        if (end5 != null && end5.perfectSample == note4.perfectSample)
                            continue;
                    }
                }

                LinkSimultaneousNotes(note4, note5);
            }
        }

        private static void CollectFlickAndFairyMetadata(
            List<NoteCreateData> notes,
            out int maxFlickSample,
            out HashSet<int> flickSamples,
            out List<int> sortedFairyEndSamples)
        {
            // 안쪽 루프가 노트마다 모든 노트를 다시 훑던 플릭·페어리 조건은 한 번만 구해 둡니다(P2).
            maxFlickSample = int.MinValue;
            flickSamples = new HashSet<int>();
            sortedFairyEndSamples = new List<int>();

            foreach (var note in notes)
            {
                if (note.noteTypeID == NoteTypeId.Flick)
                {
                    maxFlickSample = Math.Max(maxFlickSample, note.perfectSample);
                    flickSamples.Add(note.perfectSample);
                }
                else if (note.noteTypeID == NoteTypeId.Fairy)
                {
                    var fairyEnd = FirstConnectNode(note);
                    if (fairyEnd != null)
                        sortedFairyEndSamples.Add(fairyEnd.perfectSample);
                }
            }

            if (sortedFairyEndSamples.Count > 1)
                sortedFairyEndSamples.Sort();
        }

        private static void ApplyProximityFlags(
            NoteCreateData note4,
            int maxFlickSample,
            HashSet<int> flickSamples,
            List<int> sortedFairyEndSamples)
        {
            bool isTapOrHold = note4.noteTypeID == NoteTypeId.Touch || note4.noteTypeID == NoteTypeId.Hold;
            if (note4.noteTypeID == NoteTypeId.Hold && flickSamples.Contains(note4.perfectSample))
                note4.isSameTimingWithFlick = true;

            // 원본은 차이의 하한을 두지 않습니다. 뒤에 있는 플릭도 차이가 음수라 이 조건을 만족합니다. 그대로 옮깁니다.
            if (isTapOrHold && maxFlickSample != int.MinValue && (long)note4.perfectSample - maxFlickSample <= 9600L)
                note4.isNearByFrontFlick4TapOrHold = true;

            if (note4.noteTypeID != NoteTypeId.Flick || sortedFairyEndSamples.Count == 0)
                return;

            // 0 <= flickSample - fairyEndSample <= 3000  <=>  flickSample - 3000 <= fairyEndSample <= flickSample
            int minEndSample = note4.perfectSample >= int.MinValue + 3000 ? note4.perfectSample - 3000 : int.MinValue;
            int idx = sortedFairyEndSamples.BinarySearch(minEndSample);
            if (idx < 0)
                idx = ~idx;

            if (idx < sortedFairyEndSamples.Count && sortedFairyEndSamples[idx] <= note4.perfectSample)
                note4.isNearByFrontSlideEnd4Flick = true;
        }

        /// <summary>좌우 레인이 다른 두 노트가 같은 시각이면 동시 노트로 잇습니다. 원본 로더의 조건을 그대로 옮긴 것입니다.</summary>
        private static void LinkSimultaneousNotes(NoteCreateData note4, NoteCreateData note5)
        {
            if (note4.perfectSample == note5.perfectSample)
            {
                note4.simultaneouslyNote = note5;
                note5.simultaneouslyNote = note4;
            }

            var end4 = FirstConnectNode(note4);
            var end5 = FirstConnectNode(note5);

            if (note4.noteTypeID == NoteTypeId.Hold && end4 != null && end4.perfectSample == note5.perfectSample)
            {
                end4.simultaneouslyNote = note5;
                note5.simultaneouslyNote = end4;
                note5.isSimultaneouslyNoteConnectNote = true;
            }

            if (note5.noteTypeID == NoteTypeId.Hold && end5 != null && end5.perfectSample == note4.perfectSample)
            {
                note4.simultaneouslyNote = end5;
                note4.isSimultaneouslyNoteConnectNote = true;
                end5.simultaneouslyNote = note4;
            }

            if (note4.noteTypeID == NoteTypeId.Hold && note5.noteTypeID == NoteTypeId.Hold &&
                end4 != null && end5 != null && end5.perfectSample == end4.perfectSample)
            {
                end4.simultaneouslyNote = end5;
                end5.simultaneouslyNote = end4;
                end4.isSimultaneouslyNoteConnectNote = true;
                end5.isSimultaneouslyNoteConnectNote = true;
            }
        }

        /// <summary>끝 노트(connectNodeDataArray[0])를 돌려줍니다. 없으면 null입니다.</summary>
        private static NoteCreateData FirstConnectNode(NoteCreateData note)
        {
            var nodes = note?.connectNodeDataArray;
            return nodes != null && nodes.Length > 0 ? nodes[0] : null;
        }
    }

    /// <summary>GRC2.Tests가 Assembly-CSharp를 직접 참조하지 않고도 H15 후처리 동작을 검증할 수 있게 하는 스모크 헬퍼입니다.</summary>
    internal static class BmsPostProcessingSmokeHelper
    {
        internal struct Result
        {
            public int[] SortedSamples;
            public bool LastNoteMarked;
            public bool FirstNoteMarkedLast;
            public bool SimultaneousLinked;
            public bool NearFlickFlagged;
        }

        internal static Result RunSamplePostProcessing()
        {
            var lateRight = new FairyNoteEditorLoader.NoteCreateData
            {
                perfectSample = 20000,
                laneLeftRightID = NoteLaneLeftRight.Right,
                subLaneID = NoteSubLaneType.Lane_1,
                noteTypeID = NoteTypeId.Flick
            };
            var earlyLeft = new FairyNoteEditorLoader.NoteCreateData
            {
                perfectSample = 10000,
                laneLeftRightID = NoteLaneLeftRight.Left,
                subLaneID = NoteSubLaneType.Lane_1,
                noteTypeID = NoteTypeId.Touch
            };
            var earlyRight = new FairyNoteEditorLoader.NoteCreateData
            {
                perfectSample = 10000,
                laneLeftRightID = NoteLaneLeftRight.Right,
                subLaneID = NoteSubLaneType.Lane_2,
                noteTypeID = NoteTypeId.Touch
            };

            var list = new List<FairyNoteEditorLoader.NoteCreateData> { lateRight, earlyLeft, earlyRight };
            BmsNoteConverter.ApplyLoaderPostProcessing(list);

            var sortedSamples = new int[list.Count];
            for (int i = 0; i < list.Count; i++)
                sortedSamples[i] = list[i].perfectSample;

            return new Result
            {
                SortedSamples = sortedSamples,
                LastNoteMarked = list[2].isLast,
                FirstNoteMarkedLast = list[0].isLast,
                SimultaneousLinked = ReferenceEquals(earlyLeft.simultaneouslyNote, earlyRight) &&
                                     ReferenceEquals(earlyRight.simultaneouslyNote, earlyLeft),
                NearFlickFlagged = earlyLeft.isNearByFrontFlick4TapOrHold && earlyRight.isNearByFrontFlick4TapOrHold
            };
        }
    }
}
