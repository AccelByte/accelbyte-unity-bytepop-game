Shader "Byte Pop/Avatar Mask"
{
    Properties
    {
        [PerRendererData] _MainTex ("Picture", 2D) = "white" {}
        _MaskTex ("Circle alpha", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            sampler2D _MainTex, _MaskTex;
            float4 _MainTex_TexelSize, _ClipRect;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 uv : TEXCOORD0;
                float2 local : TEXCOORD1;
                fixed4 color : COLOR;
            };

            Varyings vert(appdata_full v)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.local = v.vertex.xy;
                o.color = v.color;
                o.uv.xy = v.texcoord.xy;
                // Undo AvatarView.SquareCrop for the mask only, so wide photos keep a round edge.
                float2 size = _MainTex_TexelSize.zw;
                o.uv.zw = (o.uv.xy - .5) * size / min(size.x, size.y) + .5;
                return o;
            }

            fixed4 frag(Varyings i) : SV_Target
            {
                fixed4 color = tex2D(_MainTex, i.uv.xy) * i.color;
                color.a *= tex2D(_MaskTex, i.uv.zw).a;
                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(i.local, _ClipRect);
                #endif
                return color;
            }
            ENDCG
        }
    }
}
