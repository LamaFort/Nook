Shader "Nook/Winch Reticle"
{
    Properties
    {
        _BaseColor ("Marker", Color) = (0.85, 0.88, 0.90, 1)
        _Shape ("Shape", Float) = 0
        _Contrast ("Contrast", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+100" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZTest Always
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Shape, _Contrast;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float radius = length(input.uv - 0.5);
                float contour = min(abs(radius - 0.30) - 0.038, radius - 0.043);
                float2 d = abs(input.uv - 0.5);
                if (_Shape > 1.5) contour = radius - 0.10;
                else if (_Shape > 0.5) contour = min(max(d.x - .035, d.y - .30), max(d.y - .035, d.x - .30));
                float feather = max(fwidth(radius) * 0.65, 0.005);
                half face = 1 - smoothstep(-feather, feather, contour);
                half outline = 1 - smoothstep(0.042 + .035 * _Contrast - feather, 0.042 + .035 * _Contrast + feather, contour);
                return half4(lerp(half3(0.035, 0.04, 0.04), _BaseColor.rgb, face), outline * _BaseColor.a);
            }
            ENDHLSL
        }
    }
}
