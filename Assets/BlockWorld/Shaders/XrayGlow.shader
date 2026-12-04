// ヌシの前触れ：壁越しに透けて見える紫の結晶の光（深さを無視して足し算で描く）。
Shader "BlockWorld/XrayGlow"
{
    Properties
    {
        _Color ("Color", Color) = (0.75, 0.3, 1, 1)
        _Pulse ("Pulse speed", Float) = 2.0
    }
    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        ZTest Always
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            float _Pulse;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_base v)
            {
                v2f o;
                // 板はいつもカメラを向く（ビルボード）
                float3 center = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                float3 wp = center + right * v.vertex.x + up * v.vertex.y;
                o.pos = mul(UNITY_MATRIX_VP, float4(wp, 1));
                o.uv = v.texcoord.xy - 0.5;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float d = length(i.uv) * 2.0;
                float a = saturate(1.0 - d);
                a = a * a * (0.65 + 0.35 * sin(_Time.y * _Pulse));
                return _Color * a * 0.8;
            }
            ENDCG
        }
    }
}
