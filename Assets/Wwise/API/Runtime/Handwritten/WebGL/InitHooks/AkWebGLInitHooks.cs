/*******************************************************************************
The content of this file includes portions of the proprietary AUDIOKINETIC Wwise
Technology released in source code form as part of the game integration package.
The content of this file may not be used without valid licenses to the
AUDIOKINETIC Wwise Technology.
Note that the use of the game engine is subject to the Unity(R) Terms of
Service at https://unity3d.com/legal/terms-of-service

License Usage

Licensees holding valid licenses to the AUDIOKINETIC Wwise Technology may use
this file in accordance with the end user license agreement provided with the
software or, alternatively, in accordance with the terms contained
in a written agreement between you and Audiokinetic Inc.
Copyright (c) 2026 Audiokinetic Inc.
*******************************************************************************/

#if UNITY_WEBGL && !UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Wwise.SDK;

namespace Wwise.API.Runtime.Handwritten.WebGL
{
    public class AkWebGLInitHooks
    {
        private const string EmscriptenNamespace = "Emscripten";
        private const string WorkletOptionName = "AudioWorkletProcessorUrl";
        private const uint WorkletOptionKey = (uint)AkOption_Emscripten.AkOption_Emscripten_AudioWorkletProcessorUrl;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterWebGLInitMethod()
        {
            // We don't unsubscribe, these delegates exist for the entire runtime
            AkUnitySoundEngineInitialization.Instance.PreInitializationDelegate += PreInit;
        }

        private static void PreInit(List<AkOptionNamespace> options)
        {
            // The worklet path is relative to StreamingAssets, which is where the build puts the script.
            // The browser resolves it against the page instead, so hand the Sound Engine the full URL.
            var urlOption = options.AllOptions().FirstOrDefault(o => o.Key == WorkletOptionKey);

            // Without an override, the option is absent and the Sound Engine would use its default as-is.
            var url = urlOption?.DefaultValue as string ?? AkOptionController.AK_Option_GetS(WorkletOptionKey);
            if (string.IsNullOrEmpty(url))
            {
                return;
            }

            var isAlreadyResolved = url.Contains("://") || url.StartsWith("/");
            if (isAlreadyResolved)
            {
                return;
            }

            var resolvedUrl = Application.streamingAssetsPath + "/" + url;
            if (urlOption != null)
            {
                urlOption.DefaultValue = resolvedUrl;
                return;
            }

            var emscriptenNamespace = options.FirstOrDefault(n => n.Name == EmscriptenNamespace);
            if (emscriptenNamespace == null)
            {
                emscriptenNamespace = new AkOptionNamespace { Name = EmscriptenNamespace, Options = new List<AkOptionEntry>() };
                options.Add(emscriptenNamespace);
            }

            emscriptenNamespace.Options.Add(new AkOptionEntry
            {
                Name = WorkletOptionName,
                Key = WorkletOptionKey,
                Type = "String",
                DefaultValue = resolvedUrl
            });
        }
    }
}
#endif