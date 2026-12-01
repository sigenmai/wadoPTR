// ブロック用の切り抜き（レール・鎖・ランタンなど、透ける所がある形）。BlockLit と同じで、アルファで切り抜く。
// 敵は _Flash（叩かれた瞬間に白く光る）と _Glow（攻撃の溜めで赤く光る＝避ける合図）を MaterialPropertyBlock で使う。
Shader "BlockWorld/BlockLitCutout"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
        _EmissionMap ("Emission Atlas", 2D) = "black" {}
        _EmissionStrength ("Emission Strength", Range(0, 8)) = 1.6
        _Cutoff ("Cutoff", Range(0, 1)) = 0.5
        _Flash ("Hit Flash", Range(0, 1)) = 0
        _Glow ("Windup Glow", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        LOD 100
        Cull Off

        CGPROGRAM
        #pragma surface surf Lambert vertex:vert alphatest:_Cutoff addshadow
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _EmissionMap;
        half _EmissionStrength;
        half _Flash;
        half _Glow;

        struct Input
        {
            float2 uv_MainTex;
            float4 vcol;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.vcol = v.color;
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex);
            o.Albedo = lerp(c.rgb * IN.vcol.rgb, fixed3(1, 1, 1), _Flash);
            o.Emission = tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionStrength * (1 + _Glow * 2)
                       + _Glow * half3(0.45, 0.07, 0.03) + _Flash * half3(0.9, 0.85, 0.8);
            o.Alpha = c.a;
        }
        ENDCG
    }
    Fallback "Transparent/Cutout/Diffuse"
}
