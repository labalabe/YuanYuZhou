// 电弧叠加发光：顶点色 × 强度，加法混合（One One），无光照、不写深度。
// 供 LineRenderer 画闪电：外层青色光晕 + 内层白亮芯叠加出"放电"的刺眼高光。
Shader "ZombieForest/LightningArc"
{
    Properties
    {
        _Intensity ("Intensity", Range(0.2, 4)) = 1.5
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+20"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "ForceNoShadowCasting" = "True"
        }
        Blend One One
        ZWrite Off
        ZTest LEqual
        Cull Off
        Lighting Off
        Fog { Mode Off }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"

            float _Intensity;

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.color.rgb *= _Intensity;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 加法混合：颜色乘以自身透明度作为亮度贡献，叠加到画面上
                return fixed4(i.color.rgb * i.color.a, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
