// 战斗特效发光球：加法混合（One One），颜色来自 _Color（MaterialPropertyBlock 可覆盖），
// 法线朝向越正对视线越亮，做出中心亮、边缘暗的发光团。
// 供 CombatFXDriver 的爆炸/火焰/冰霜/火花粒子使用。
Shader "ZombieForest/CombatGlow"
{
    Properties
    {
        _Color ("Glow Color (premultiplied by alpha)", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+21"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "ForceNoShadowCasting" = "True"
        }
        Blend One One
        ZWrite Off
        ZTest LEqual
        Cull Back
        Lighting Off
        Fog { Mode Off }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"

            fixed4 _Color;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 n : TEXCOORD0;
                float3 v : TEXCOORD1;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.n = UnityObjectToWorldNormal(v.normal);
                o.v = WorldSpaceViewDir(v.vertex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float d = saturate(dot(normalize(i.n), normalize(i.v)));
                float core = 0.30 + 0.70 * d * d;
                return fixed4(_Color.rgb * _Color.a * core, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
