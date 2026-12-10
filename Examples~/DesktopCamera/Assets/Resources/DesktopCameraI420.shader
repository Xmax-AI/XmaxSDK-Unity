// DesktopCameraI420.shader
// XmaxSDK
// Copyright (c) 2026 XMAX.AI PTE. LTD.

Shader "Xmax/Examples/DesktopCameraI420"
{
    Properties
    {
        _YTex ("Luminance", 2D) = "black" {}
        _UTex ("Chroma U", 2D) = "gray" {}
        _VTex ("Chroma V", 2D) = "gray" {}
        _Rotation ("Clockwise rotation", Float) = 0
    }

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _YTex;
            sampler2D _UTex;
            sampler2D _VTex;
            float _Rotation;

            fixed4 frag(v2f_img input) : SV_Target
            {
                float2 uv = float2(input.uv.x, 1.0 - input.uv.y);
                if (_Rotation == 90)
                    uv = float2(uv.y, 1.0 - uv.x);
                else if (_Rotation == 180)
                    uv = 1.0 - uv;
                else if (_Rotation == 270)
                    uv = float2(1.0 - uv.y, uv.x);

                float y = 1.1644 * (tex2D(_YTex, uv).r - 16.0 / 255.0);
                float u = tex2D(_UTex, uv).r - 128.0 / 255.0;
                float v = tex2D(_VTex, uv).r - 128.0 / 255.0;
                float3 rgb = saturate(float3(y + 1.5960 * v, y - 0.3918 * u - 0.8130 * v, y + 2.0172 * u));

                #ifndef UNITY_COLORSPACE_GAMMA
                rgb = GammaToLinearSpace(rgb);
                #endif
                return fixed4(rgb, 1.0);
            }
            ENDCG
        }
    }
}
