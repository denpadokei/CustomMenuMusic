using HarmonyLib;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace CustomMenuMusic.Harmony
{
    [HarmonyPatch(typeof(SongPreviewPlayer), nameof(SongPreviewPlayer.Update))]
    public class SongPreviewPlayerUpdatePatch
    {
        private const int CrossfadeToArgumentCount = 6;
        private const int StartTimeArgumentIndex = 2;
        private const int MaxArgumentScanDepth = 32;

        /// <summary>
        /// Update 関数内で呼ばれる SongPreviewPlayer.CrossfadeTo(AudioClip, float, float, float, bool, Action) の
        /// startTime 引数に渡される 0f を -1f に置き換える。
        /// CrossfadeToPatch 側は startTime == -1 を合図にランダムな再生位置を選ぶ。
        /// IL の命令位置はゲームのバージョンごとに変わるため、呼び出しと各引数を積む命令を
        /// スタック解析で特定する (壊れやすい命令インデックスのハードコードはしない)。
        /// </summary>
        /// <param name="instructions"></param>
        /// <returns></returns>
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = instructions.ToList();
            for (var i = 0; i < codes.Count; i++) {
                if (!IsTargetCrossfadeToCall(codes[i], out var method)) {
                    continue;
                }

                var startTimeIndex = FindArgumentInstructionIndex(codes, i, method, StartTimeArgumentIndex);
                if (startTimeIndex < 0) {
                    continue;
                }

                var startTime = codes[startTimeIndex];
                if (startTime.opcode != OpCodes.Ldc_R4 || !(startTime.operand is float value) || value != 0f) {
                    continue;
                }

                var replacement = new CodeInstruction(OpCodes.Ldc_R4, -1f);
                replacement.labels.AddRange(startTime.labels);
                replacement.blocks.AddRange(startTime.blocks);
                codes[startTimeIndex] = replacement;
            }
            return codes;
        }

        private static bool IsTargetCrossfadeToCall(CodeInstruction code, out MethodInfo method)
        {
            method = null;
            if (code.opcode != OpCodes.Call && code.opcode != OpCodes.Callvirt) {
                return false;
            }

            var candidate = code.operand as MethodInfo;
            if (candidate == null
                || candidate.DeclaringType != typeof(SongPreviewPlayer)
                || candidate.Name != nameof(SongPreviewPlayer.CrossfadeTo)) {
                return false;
            }

            var parameters = candidate.GetParameters();
            if (parameters.Length != CrossfadeToArgumentCount
                || parameters[StartTimeArgumentIndex].ParameterType != typeof(float)) {
                return false;
            }

            method = candidate;
            return true;
        }

        /// <summary>
        /// call 命令の直前からスタックを逆算し、指定した引数 (<paramref name="argumentIndex"/>) を積む命令の位置を返す。
        /// 引数は this, 第 0 引数, 第 1 引数, ... の順に積まれるので、スタックの深さ (this を含む) が d のとき
        /// 積まれた値は第 (d - 2) 引数にあたる。call の入力 (それより下のスタック) には踏み込まない。
        /// </summary>
        private static int FindArgumentInstructionIndex(List<CodeInstruction> codes, int callIndex, MethodInfo method, int argumentIndex)
        {
            var depth = method.GetParameters().Length + 1; // arguments + this receiver
            var steps = 0;
            for (var j = callIndex - 1; j >= 0 && steps < MaxArgumentScanDepth; j--, steps++) {
                if (!TryGetStackEffect(codes[j], out var popped, out var pushed)) {
                    return -1;
                }
                if (pushed > 1) {
                    return -1;
                }

                if (pushed == 1 && depth - 2 == argumentIndex) {
                    // 値が call の結果なら ldc.r4 ではないので対象外。
                    return popped == 0 ? j : -1;
                }

                depth = depth - pushed + popped;
                if (depth <= 1) {
                    return -1; // 残りは this のみ
                }
                if (popped > 0) {
                    return -1; // これより下は call の入力であり直接の引数ではない
                }
            }
            return -1;
        }

        private static bool TryGetStackEffect(CodeInstruction code, out int popped, out int pushed)
        {
            popped = 0;
            pushed = 0;

            if (code.opcode == OpCodes.Call || code.opcode == OpCodes.Callvirt) {
                var method = code.operand as MethodBase;
                if (method == null) {
                    return false;
                }
                popped = method.GetParameters().Length + (method.IsStatic ? 0 : 1);
                pushed = method is MethodInfo methodInfo && methodInfo.ReturnType != typeof(void) ? 1 : 0;
                return true;
            }
            if (code.opcode == OpCodes.Newobj) {
                var constructor = code.operand as ConstructorInfo;
                if (constructor == null) {
                    return false;
                }
                popped = constructor.GetParameters().Length;
                pushed = 1;
                return true;
            }

            popped = GetPopCount(code.opcode.StackBehaviourPop);
            pushed = GetPushCount(code.opcode.StackBehaviourPush);
            return popped >= 0 && pushed >= 0;
        }

        private static int GetPopCount(StackBehaviour behaviour)
        {
            switch (behaviour) {
                case StackBehaviour.Pop0:
                    return 0;
                case StackBehaviour.Pop1:
                case StackBehaviour.Popi:
                case StackBehaviour.Popref:
                    return 1;
                case StackBehaviour.Pop1_pop1:
                case StackBehaviour.Popi_pop1:
                case StackBehaviour.Popi_popi:
                case StackBehaviour.Popi_popi8:
                case StackBehaviour.Popi_popr4:
                case StackBehaviour.Popi_popr8:
                case StackBehaviour.Popref_pop1:
                case StackBehaviour.Popref_popi:
                    return 2;
                case StackBehaviour.Popi_popi_popi:
                case StackBehaviour.Popref_popi_popi:
                case StackBehaviour.Popref_popi_popi8:
                case StackBehaviour.Popref_popi_popr4:
                case StackBehaviour.Popref_popi_popr8:
                case StackBehaviour.Popref_popi_popref:
                case StackBehaviour.Popref_popi_pop1:
                    return 3;
                default:
                    return -1; // Varpop など
            }
        }

        private static int GetPushCount(StackBehaviour behaviour)
        {
            switch (behaviour) {
                case StackBehaviour.Push0:
                    return 0;
                case StackBehaviour.Push1:
                case StackBehaviour.Pushi:
                case StackBehaviour.Pushi8:
                case StackBehaviour.Pushr4:
                case StackBehaviour.Pushr8:
                case StackBehaviour.Pushref:
                    return 1;
                case StackBehaviour.Push1_push1:
                    return 2;
                default:
                    return -1; // Varpush など
            }
        }
    }
}
