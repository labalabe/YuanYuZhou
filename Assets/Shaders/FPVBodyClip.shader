Shader "ZombieForest/FPVBodyClip"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1.0
        _Color ("Tint", Color) = (1,1,1,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.3
        _ClipY ("Clip Height (local Y)", Float) = 1.52
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        // 相机就站在身体内部（胸口以上已裁掉），必须双面渲染，
        // 否则背面剔除会让人低头时看到破面/空洞。
        Cull Off
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard vertex:vert fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex;
        sampler2D _BumpMap;
        half _BumpScale;
        fixed4 _Color;
        half _Glossiness;
        float _ClipY;
        struct Input { float2 uv_MainTex; float2 uv_BumpMap; float localY; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.uv_MainTex = v.texcoord.xy;
            o.uv_BumpMap = v.texcoord.xy;
            o.localY = v.vertex.y;
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            clip(_ClipY - IN.localY);
            o.Albedo = tex2D(_MainTex, IN.uv_MainTex).rgb * _Color.rgb;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_BumpMap), _BumpScale);
            o.Smoothness = _Glossiness;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
