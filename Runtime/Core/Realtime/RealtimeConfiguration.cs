//
//  RealtimeConfiguration.cs
//  XmaxSDK
//
//  Author: 翁跃庭 (Yueting Weng)
//  GitHub: https://github.com/XingMai/XmaxSDK-Unity
//
//  Copyright (c) 2026 XMAX.AI PTE. LTD.
//

namespace Xmax.SDK
{

    /// <summary>The model and adaptive transport settings for a realtime manager.</summary>
    public sealed class RealtimeConfiguration
    {

#pragma warning disable CS0618 // Keep the default model for callers that omit it.
        /// <summary>The built-in model selected when no model is supplied.</summary>
        internal const RealtimeModel DefaultModel = RealtimeModel.X2_1;
#pragma warning restore CS0618

        /// <summary>The supported realtime generation model.</summary>
        public RealtimeModel Model { get; }

        /// <summary>Whether uplink and downlink adapt automatically; disabled connections start at L1.</summary>
        public bool IsAdaptiveQualityEnabled { get; }

        /// <summary>The exact identifier sent to the server when opening a session.</summary>
        internal string RequestedModelId { get; }

        /// <summary>The registered sizing rules for the locally selected model.</summary>
        internal ModelDefinition Definition => RealtimeModelRegistry.Get(Model);

        /// <summary>Creates realtime settings with X2.1 and adaptive quality enabled.</summary>
        public RealtimeConfiguration()
            : this(DefaultModel)
        {
        }

        /// <summary>Creates X2.1 settings with the specified adaptive quality mode.</summary>
        public RealtimeConfiguration(
            bool isAdaptiveQualityEnabled
        )
            : this(
                DefaultModel,
                isAdaptiveQualityEnabled
            )
        {
        }

        /// <summary>Creates realtime settings for a supported model.</summary>
        public RealtimeConfiguration(
            RealtimeModel model,
            bool isAdaptiveQualityEnabled = true
        )
        {
            RequestedModelId = model.GetId();
            Model = model;
            IsAdaptiveQualityEnabled = isAdaptiveQualityEnabled;
        }

        /// <summary>Creates realtime settings for an exact server model ID.</summary>
        ///
        /// <remarks>Unknown IDs use X2.1 media settings locally and are sent to the server as supplied.</remarks>
        /// <param name="model">The nonblank server model identifier.</param>
        /// <param name="isAdaptiveQualityEnabled">Whether transport quality adapts automatically.</param>
        public RealtimeConfiguration(
            string model,
            bool isAdaptiveQualityEnabled = true
        )
        {
            if (string.IsNullOrWhiteSpace(model))
                throw new XmaxException(
                    XmaxErrorCode.InvalidConfiguration,
                    "Model ID must not be blank."
                );

            RequestedModelId = model;
            Model = RealtimeModelRegistry.Resolve(model);
            IsAdaptiveQualityEnabled = isAdaptiveQualityEnabled;
        }
    }
}
