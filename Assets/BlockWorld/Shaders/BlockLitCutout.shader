// ブロック用の切り抜き（レール・鎖・ランタンなど、透ける所がある形）。BlockLit と同じで、アルファで切り抜く。
Shader "BlockWorld/BlockLitCutout"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
        _EmissionMap ("Emission Atlas", 2D) = "black" {}
        _EmissionStrength ("Emission Strength", Range(0, 8)) = 1.6
        _Cutoff ("Cutoff", Range(0, 1)) = 0.5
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
            o.Albedo = c.rgb * IN.vcol.rgb;
            o.Emission = tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionStrength;
            o.Alpha = c.a;
        }
        ENDCG
    }
    Fallback "Transparent/Cutout/Diffuse"
}
