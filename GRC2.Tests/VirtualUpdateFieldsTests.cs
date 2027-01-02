using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GRC2.Core;
using GRC2.Tests.GameMono;
using Xunit;

namespace GRC2.Tests
{
    /// <summary>
    /// 110차 감사(2026-12-12, v0.9.89): 가상 업데이트(R45)를 이름으로 찾는 필드와 게임 상수까지 넓힘.
    /// 게임이 필드 이름·형식이나 enum 값을 바꾸면, 모드 시작이 죽지 않고 시작 점검이 바뀐 것을 하나도 빠뜨리지 않고 이름으로 알려야 합니다.
    /// </summary>
    public class VirtualUpdateFieldsTests
    {
        private static bool FullSweep =>
            string.Equals(Environment.GetEnvironmentVariable("GRC2_UPDATE_SWEEP"), "full", StringComparison.OrdinalIgnoreCase);

        private static GameCompatibility.FieldContract[] Fields => GameCompatibility.FieldContracts;

        /// <summary>한 번에 모두 바꿉니다. 하나가 다른 하나의 점검을 막으면 빠진 이름으로 드러납니다.</summary>
        [Fact]
        public void EveryFieldRenamedAtOnce_AllAreNamed() =>
            CheckAll(Fields.Select(f => (Label(f), (Action<VirtualGameUpdate>)(u => u.RenameField(f.Owner, f.Name)))).ToArray());

        [Fact]
        public void EveryFieldTypeChangedAtOnce_AllAreNamed() =>
            CheckAll(Fields.Select(f => (Label(f), (Action<VirtualGameUpdate>)(u => u.ChangeFieldType(f.Owner, f.Name)))).ToArray());

        [Fact]
        public void EveryConstantShiftedAtOnce_AllAreNamed() =>
            CheckAll(Constants());

        private static (string Name, Action<VirtualGameUpdate> Change)[] Constants() =>
            GameCompatibility.ConstantContracts
                .Select(c => (c.Description, (Action<VirtualGameUpdate>)(u => u.ShiftConstant(c.OwnerFullName, c.MemberName)))).ToArray();

        private static string Label(GameCompatibility.FieldContract field) => field.Owner.Name + "." + field.Name;

        private static void CheckAll((string Name, Action<VirtualGameUpdate> Change)[] changes)
        {
            Assert.True(changes.Length > 30);
            using (var update = new VirtualGameUpdate())
            {
                foreach (var change in changes)
                    change.Change(update);
                Assert.Empty(Problems(update.Run(), changes.Select(c => c.Name)));
            }
        }

        private static IEnumerable<string> Problems(ILookup<string, string> report, IEnumerable<string> names)
        {
            string compat = string.Join("\n", report["compat"]);
            foreach (string unsafePatch in report["unsafe_patch"])
                yield return "깨진 패치가 걸림 - " + unsafePatch;
            if (!compat.Contains("verdict=problems"))
                yield return "시작 점검이 통과로 나옴";
            foreach (string name in names.Where(n => !compat.Contains(n)))
                yield return "보고서에 이름이 없음 - " + name;
        }

        /// <summary>하나씩 바꿔 봅니다(다른 것이 멀쩡할 때도 걸리는지). 평소에는 셋만, <c>GRC2_UPDATE_SWEEP=full</c>이면 전부(약 140개).</summary>
        [Fact]
        public void EachChangeAlone_IsNamed()
        {
            var all = Fields.Select(f => ("이름 " + Label(f), Label(f), (Action<VirtualGameUpdate>)(u => u.RenameField(f.Owner, f.Name))))
                .Concat(Fields.Select(f => ("형식 " + Label(f), Label(f), (Action<VirtualGameUpdate>)(u => u.ChangeFieldType(f.Owner, f.Name)))))
                .Concat(Constants().Select(c => ("값 " + c.Name, c.Name, c.Change))).ToArray();
            var chosen = FullSweep ? all : new[] { all[0], all[Fields.Length + 3], all[all.Length - 1] };

            var problems = new ConcurrentBag<string>();
            Parallel.ForEach(chosen, new ParallelOptions { MaxDegreeOfParallelism = 8 }, item =>
            {
                try
                {
                    using (var update = new VirtualGameUpdate())
                    {
                        item.Item3(update);
                        foreach (string problem in Problems(update.Run(), new[] { item.Item2 }))
                            problems.Add(item.Item1 + ": " + problem);
                    }
                }
                catch (Exception ex)
                {
                    problems.Add(item.Item1 + ": 모드 시작이 멈춤 - " + ex.Message.Substring(0, Math.Min(300, ex.Message.Length)));
                }
            });
            Assert.True(problems.IsEmpty, string.Join("\n", problems.OrderBy(p => p, StringComparer.Ordinal)));
        }
    }
}
