// 落日松林天空：三段竖向渐变 + 太阳大范围光晕 + 太阳圆盘。
// 纯插画平涂风，不受光照/雾影响；太阳方向由 ForestBuilder 按场景平行光反向写入。
Shader "ZombieForest/SunsetSky"
{
    Properties
    {
        _HorizonColor ("Horizon Color", Color) = (1.0, 0.82, 0.58, 1)
        _MidColor ("Mid Color", Color) = (0.96, 0.69, 0.53, 1)
        _TopColor ("Top Color", Color) = (0.82, 0.54, 0.48, 1)
        _GroundColor ("Below Horizon", Color) = (0.60, 0.40, 0.31, 1)
        _GlowColor ("Sun Glow Color", Color) = (1.0, 0.92, 0.72, 1)
        _SunDir ("Sun Direction (to sun)", Vector) = (0, 0.2, 0.98, 0)
        _SunSize ("Sun Radius (rad)", Range(0.005, 0.25)) = 0.055
        _GlowPower ("Glow Tightness", Range(1, 24)) = 4.5
        _GlowStrength ("Glow Strength", Range(0, 1)) = 0.85
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off
        Fog { Mode Off }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            fixed4 _HorizonColor;
            fixed4 _MidColor;
            fixed4 _TopColor;
            fixed4 _GroundColor;
            fixed4 _GlowColor;
            float4 _SunDir;
            float _SunSize;
            float _GlowPower;
            float _GlowStrength;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 s = normalize(_SunDir.xyz);
                float up = saturate(d.y);

                // 三段渐变：地平线暖桃 → 半空橘粉 → 顶部灰玫瑰
                float3 col = lerp(_HorizonColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.20, up));
                col = lerp(col, _TopColor.rgb, smoothstep(0.16, 0.62, up));
                col = lerp(_GroundColor.rgb, col, smoothstep(-0.14, 0.01, d.y));

                float sd = saturate(dot(d, s));

                // 太阳周围的大范围光晕（偏硬边，接近平涂插画的亮区）
                float glow = pow(sd, _GlowPower);
                col = lerp(col, _GlowColor.rgb, glow * _GlowStrength);

                // 低空水平方向的暖雾亮带
                float band = 1.0 - smoothstep(0.0, 0.15, abs(d.y - 0.035));
                band *= 0.35 + 0.65 * saturate(sd * 0.5 + 0.55);
                col = lerp(col, _GlowColor.rgb, band * 0.22);

                // 太阳圆盘
                float ang = acos(clamp(sd, -1.0, 1.0));
                float disc = 1.0 - smoothstep(_SunSize * 0.72, _SunSize, ang);
                col = lerp(col, _GlowColor.rgb, disc);

                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
