// ブロック用：アトラスの色 × 頂点の色（面の向きの陰・角の暗がり）を Lambert の光と霧で描く。
// 発光マップ（溶岩・ランタン・炉・結晶）は Emission に出し、メタパスでライトマップの焼き込みにも光を足す。
// 不透明。影は受けるが、落とす計算は省く（洞窟は暗く、焼き込みの光が主なので）。
Shader "BlockWorld/BlockLit"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
        _EmissionMap ("Emission Atlas", 2D) = "black" {}
        _EmissionStrength ("Emission Strength", Range(0, 8)) = 1.6
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 100

        CGPROGRAM
        #pragma surface surf Lambert vertex:vert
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
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
