using UnityEngine;

namespace BytePop
{
    [CreateAssetMenu(menuName = "Byte Pop/Rules")]
    public sealed class BytePopRules : ScriptableObject
    {
        public BytePopRuleValues values = new BytePopRuleValues();

        public static BytePopRuleValues Load() =>
            Resources.Load<BytePopRules>("BytePopRules")?.values ?? new BytePopRuleValues();
    }
}
