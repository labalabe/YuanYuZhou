// 僵尸程序化步态：顶点着色器里按烘焙权重摆动四肢（髋/膝/肩 + 躯干下沉），
// 不需要骨骼。每个僵尸通过 MaterialPropertyBlock 传自己的 _WalkPhase/_WalkAmt。
Shader "ZombieForest/ZombieWalk"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.12
        _Metallic ("Metallic", Range(0,1)) = 0.0
        _HipY ("Hip Y (local)", Float) = 0.988
        _KneeY ("Knee Y (local)", Float) = 0.513
        _HipZ ("Leg Z (local)", Float) = -0.03
        _LegLen ("Leg Length", Float) = 0.988
        _ShoulderY ("Shoulder Y (local)", Float) = 1.558
        _ShoulderZ ("Shoulder Z (local)", Float) = 0.0
        _WalkPhase ("Walk Phase", Float) = 0.0
        _WalkAmt ("Walk Amount", Range(0,1)) = 1.0
        _StrideAngle ("Leg Swing Angle (rad)", Range(0,1.2)) = 0.42
        _ArmSwing ("Arm Swing Scale", Range(0,2)) = 0.75
        _KneeBend ("Knee Bend Angle (rad)", Range(0,1.5)) = 0.55
        _Highlight ("Hit Rim Highlight", Range(0,1)) = 0.0
        _HighlightColor ("Rim Color", Color) = (1.0, 0.45, 0.25, 1.0)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard vertex:vert
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color;
        half _Glossiness;
        half _Metallic;
        float _HipY, _KneeY, _HipZ, _LegLen, _ShoulderY, _ShoulderZ;
        float _WalkPhase, _WalkAmt, _StrideAngle, _ArmSwing, _KneeBend;

        struct Input { float2 uv_MainTex; float3 viewDir; float3 worldNormal; };

        float _Highlight;
        fixed4 _HighlightColor;

        float3 RotX(float3 p, float a)
        {
            float c = cos(a), s = sin(a);
            return float3(p.x, p.y * c - p.z * s, p.y * s + p.z * c);
        }

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);

            float3 p = v.vertex.xyz;
            float3 n = v.normal;

            // 权重由 ZombieRig.Bake 写进 uv2/uv3/uv4：
            // uv2.x/y = +X/-X 腿权重；uv3.x/y = +X/-X 手臂权重；uv4.x = 小腿权重
            float wLegP = v.texcoord1.x;
            float wLegN = v.texcoord1.y;
            float wArmP = v.texcoord2.x;
            float wArmN = v.texcoord2.y;
            float wShin = v.texcoord3.x;

            float amt = saturate(_WalkAmt);
            float sL = sin(_WalkPhase);
            float cL = cos(_WalkPhase);
            float stride = _StrideAngle * amt;
            float kneeAmt = _KneeBend * amt;

            // 髋关节绕 X 轴：负角 = 向前(+Z)摆
            float hipP = -sL * stride;
            float hipN =  sL * stride;
            // 膝盖在向前摆腿的半圈弯曲（脚跟往后上方收）
            float kneeP = max(0.0, cL) * kneeAmt;
            float kneeN = max(0.0, -cL) * kneeAmt;

            float3 hipPivot = float3(0.0, _HipY, _HipZ);
            float3 kneePivot = float3(0.0, _KneeY, _HipZ);

            float3 q = p;
            float3 nq = n;

            if (wLegP > 0.0005)
            {
                float3 bent = kneePivot + RotX(p - kneePivot, kneeP);
                float3 lr = lerp(p, bent, wShin);
                lr = hipPivot + RotX(lr - hipPivot, hipP);
                q = lerp(q, lr, wLegP);
                nq = lerp(nq, RotX(n, hipP), wLegP);
            }
            if (wLegN > 0.0005)
            {
                float3 bent = kneePivot + RotX(p - kneePivot, kneeN);
                float3 lr = lerp(p, bent, wShin);
                lr = hipPivot + RotX(lr - hipPivot, hipN);
                q = lerp(q, lr, wLegN);
                nq = lerp(nq, RotX(n, hipN), wLegN);
            }

            // 手臂绕肩关节前后摆，与同侧腿反相
            float3 shoulderPivot = float3(0.0, _ShoulderY, _ShoulderZ);
            float armAmp = stride * _ArmSwing;
            if (wArmP > 0.0005)
            {
                float a = sL * armAmp;
                float3 ar = shoulderPivot + RotX(q - shoulderPivot, a);
                q = lerp(q, ar, wArmP);
                nq = lerp(nq, RotX(n, a), wArmP);
            }
            if (wArmN > 0.0005)
            {
                float a = -sL * armAmp;
                float3 ar = shoulderPivot + RotX(q - shoulderPivot, a);
                q = lerp(q, ar, wArmN);
                nq = lerp(nq, RotX(n, a), wArmN);
            }

            // 双腿分开时身体自然下沉，让支撑脚保持贴地（消除滑行感）
            q.y -= _LegLen * (1.0 - cos(stride * abs(sL)));

            v.vertex.xyz = q;
            v.normal = normalize(nq);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = c.rgb;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Alpha = c.a;

            // 命中轮廓高光：Fresnel 边缘随命中强度点亮，用自定义颜色标记受击僵尸。
            // worldNormal 是表面插值法线，viewDir 指向相机；边缘处法线⊥视线 → 边缘最亮。
            if (_Highlight > 0.001)
            {
                float3 N = normalize(IN.worldNormal);
                float3 V = normalize(IN.viewDir);
                float rim = 1.0 - saturate(abs(dot(N, V)));
                rim = pow(rim, 2.2);
                o.Emission += _HighlightColor.rgb * rim * _Highlight * 2.4;
            }
        }
        ENDCG
    }
    FallBack "Diffuse"
}
