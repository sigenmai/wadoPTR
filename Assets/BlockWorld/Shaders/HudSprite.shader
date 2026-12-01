// HUD のドット絵（いつも手前に描く。壁に近づいても埋もれない）。_Fill：下から何割まで描くか（体力の玉の液体）。
Shader "BlockWorld/HudSprite"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Fill ("Fill (0..1 from bottom)", Range(0, 1)) = 1
        _FillMin ("Sprite V min", Float) = 0
        _FillMax ("Sprite V max", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Overlay+10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; fixed4 _Color; float _Fill, _FillMin, _FillMax;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord.xy; return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                float t = (i.uv.y - _FillMin) / max(_FillMax - _FillMin, 1e-5);
                clip(_Fill - t);
                fixed4 c = tex2D(_MainTex, i.uv) * _Color;
                clip(c.a - 0.01);
                return c;
            }
            ENDCG
        }
    }
}
