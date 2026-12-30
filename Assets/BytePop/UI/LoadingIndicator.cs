using UnityEngine;
namespace BytePop
{
    public sealed class LoadingIndicator : MonoBehaviour
    {
        private void Update()=>transform.localScale=Vector3.one*(.9f+.1f*Mathf.Sin(Time.unscaledTime*5));
        private void OnDisable()=>transform.localScale=Vector3.one;
    }
}
