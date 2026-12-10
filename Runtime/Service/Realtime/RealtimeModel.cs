//
//  RealtimeModel.cs
//  XmaxSDK
//
//  Author: 翁跃庭 (Yueting Weng)
//  GitHub: https://github.com/XingMai/XmaxSDK-Unity
//
//  Copyright (c) 2026 XMAX.AI PTE. LTD.
//

using System;
using System.Collections.Generic;

namespace Xmax.SDK
{

    /// <summary>
    /// A realtime generation model supported by XmaxSDK.
    /// </summary>
    public enum RealtimeModel
    {

        /// <summary>
        /// The X2.1 realtime generation model.
        /// </summary>
        [Obsolete("X2.1 will be phased out. Use RealtimeModel.X2_2 for new integrations.")]
        X2_1 = 0,

        /// <summary>
        /// The X2.1 Flash realtime generation model.
        /// </summary>
        [Obsolete("X2.1 Flash will be phased out. Use RealtimeModel.X2_2_Flash for new integrations.")]
        X2_1_Flash = 1,

        /// <summary>The X2.2 realtime generation model.</summary>
        X2_2 = 2,

        /// <summary>The X2.2 Flash realtime generation model.</summary>
        X2_2_Flash = 3
    }

    /// <summary>Returns model metadata and video capabilities for a built-in model.</summary>
    public static class RealtimeModelExtensions
    {

        /// <summary>Returns the identifier used by the realtime service.</summary>
        public static string GetId(
            this RealtimeModel model
        ) => RealtimeModelRegistry.Get(model).Name;

        /// <summary>Returns the name shown to developers and users.</summary>
        public static string GetDisplayName(
            this RealtimeModel model
        ) => RealtimeModelRegistry.Get(model).DisplayName;

        /// <summary>Returns the model's supported sizes and recommended frame rates.</summary>
        public static IReadOnlyList<RealtimeVideoFormat> GetSupportedVideoFormats(
            this RealtimeModel model
        ) => model.GetCapabilities().SupportedVideoFormats;

        /// <summary>Returns the default portrait video format.</summary>
        public static RealtimeVideoFormat GetDefaultCameraFormat(
            this RealtimeModel model
        ) => model.GetCapabilities().DefaultCameraVideoFormat;

        /// <summary>Returns the model's immutable media limits and formats.</summary>
        public static RealtimeModelCapabilities GetCapabilities(
            this RealtimeModel model
        ) => RealtimeModelRegistry.Get(model).Capabilities;
    }
}
