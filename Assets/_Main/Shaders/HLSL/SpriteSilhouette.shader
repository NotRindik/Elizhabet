Shader "Eliza/Sprite Silhouette"
{
    Properties
    {
        [HideInInspector] [NoScaleOffset] _MainTex ("Sprite Texture", 2D) = "white" {}
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

    TEXTURE2D(_MainTex);
    SAMPLER(sampler_MainTex);

    struct Attributes
    {
        COMMON_2D_INPUTS
        half4 color : COLOR;
    };

    struct Varyings
    {
        COMMON_2D_OUTPUTS
        half4 color : COLOR;
    };

    Varyings Vertex(Attributes input)
    {
        Varyings o = (Varyings)0;
        UNITY_SETUP_INSTANCE_ID(input);
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
        SetUpSpriteInstanceProperties();
        input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
        o.positionCS = TransformObjectToHClip(input.positionOS);
        o.uv = input.uv;
        o.color = input.color * unity_SpriteColor;
        return o;
    }

    half4 Fragment(Varyings input) : SV_Target
    {
        half alpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
        clip(alpha - 0.5);
        return input.color;
    }
    ENDHLSL

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
