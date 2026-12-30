using UnityEngine;
using UnityEngine.UI;

namespace BytePop
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LoadingSpinner : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            const int segments = 32;
            const float arc = 290f * Mathf.Deg2Rad;
            Rect bounds = rectTransform.rect;
            float radius = Mathf.Min(bounds.width, bounds.height) * .45f;

            for (int i = 0; i <= segments; i++)
            {
                float fraction = (float)i / segments;
                float angle = fraction * arc;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Color tint = color;
                tint.a *= Mathf.Lerp(.12f, 1f, fraction);
                mesh.AddVert(bounds.center + direction * radius, tint, Vector2.zero);
                mesh.AddVert(bounds.center + direction * (radius * .71f), tint, Vector2.zero);

                if (i == 0) continue;
                int index = 2 * i;
                mesh.AddTriangle(index - 2, index - 1, index);
                mesh.AddTriangle(index, index - 1, index + 1);
            }
        }

        private void Update() => rectTransform.Rotate(0f, 0f, -300f * Time.unscaledDeltaTime);
    }
}
