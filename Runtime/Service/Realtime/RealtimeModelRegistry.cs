//
//  RealtimeModelRegistry.cs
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
    /// Registers each built-in server model and its immutable capabilities once.
    /// </summary>
    internal static class RealtimeModelRegistry
    {

        /// <summary>The minimum local media and uplink area for current models, in pixels.</summary>
        private const int MinimumInputPixels = 200_000;

        /// <summary>The sizing capabilities shared by the standard models.</summary>
        private static readonly RealtimeModelCapabilities StandardCapabilities = CreateStandardCapabilities();

        /// <summary>
        /// The model definitions indexed by public model identity.
        /// </summary>
        private static readonly IReadOnlyDictionary<RealtimeModel, ModelDefinition> Definitions =
            new Dictionary<RealtimeModel, ModelDefinition>
            {
#pragma warning disable CS0618 // Keep the existing server IDs and sizing rules for integrations using deprecated models.
                [RealtimeModel.X2_1] = new ModelDefinition(
                    "x2.1",
                    "X2.1",
                    StandardCapabilities
                ),
                [RealtimeModel.X2_1_Flash] = new ModelDefinition(
                    "x2.1-flash",
                    "X2.1-Flash",
                    CreateFlashCapabilities(0)
                ),
#pragma warning restore CS0618
                [RealtimeModel.X2_2] = new ModelDefinition(
                    "x2.2",
                    "X2.2",
                    StandardCapabilities
                ),
                [RealtimeModel.X2_2_Flash] = new ModelDefinition(
                    "x2.2-flash",
                    "X2.2-Flash",
                    CreateFlashCapabilities(MinimumInputPixels)
                )
            };

        /// <summary>Creates the standard models' sizing capabilities.</summary>
        private static RealtimeModelCapabilities CreateStandardCapabilities()
        {
            return new RealtimeModelCapabilities(
                MinimumInputPixels,
                2_100_000,
                32,
                new RealtimeVideoFormat(
                    1080,
                    1920,
                    30
                ),
                new RealtimeVideoSize(
                    1920,
                    1080
                ),
                new RealtimeVideoSize(
                    1080,
                    1920
                ),
                new RealtimeVideoSize(
                    1408,
                    1408
                ),
                new RealtimeVideoSize(
                    1152,
                    1536
                ),
                new RealtimeVideoSize(
                    1536,
                    1152
                )
            );
        }

        /// <summary>Creates Flash sizing capabilities with the model's minimum input area.</summary>
        ///
        /// <param name="minimumPixels">The minimum input area, or zero for no minimum.</param>
        private static RealtimeModelCapabilities CreateFlashCapabilities(
            int minimumPixels
        )
        {
            return new RealtimeModelCapabilities(
                minimumPixels,
                960 * 960,
                32,
                new RealtimeVideoFormat(
                    704,
                    1280,
                    30
                ),
                new RealtimeVideoSize(
                    704,
                    1280
                ),
                new RealtimeVideoSize(
                    1280,
                    704
                ),
                new RealtimeVideoSize(
                    960,
                    960
                ),
                new RealtimeVideoSize(
                    1024,
                    768
                ),
                new RealtimeVideoSize(
                    768,
                    1024
                )
            );
        }

        /// <summary>Resolves a known server ID or uses the default model for local sizing.</summary>
        internal static RealtimeModel Resolve(
            string id
        )
        {
            foreach (var entry in Definitions)
            {
                if (string.Equals(
                    entry.Value.Name,
                    id,
                    StringComparison.Ordinal
                ))
                    return entry.Key;
            }

            return RealtimeConfiguration.DefaultModel;
        }

        /// <summary>
        /// Returns a registered model definition or rejects an unknown model identity.
        /// </summary>
        internal static ModelDefinition Get(
            RealtimeModel model
        )
        {
            if (Definitions.TryGetValue(
                model,
                out var definition
            ))
            {
                return definition;
            }

            throw new ArgumentOutOfRangeException(
                nameof(model),
                model,
                "Realtime model is not registered."
            );
        }

    }
}
