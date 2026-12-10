//
//  DesktopCameraDemo.cs
//  XmaxSDK
//
//  Author: 翁跃庭 (Yueting Weng)
//  GitHub: https://github.com/XingMai/XmaxSDK-Unity
//  Copyright (c) 2026 XMAX.AI PTE. LTD.
//

using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Xmax.SDK;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Xmax.Examples
{

    /// <summary>Captures a desktop camera, submits external frames, and displays the generated video.</summary>
    public sealed class DesktopCameraDemo : MonoBehaviour
    {

        /// <summary>The requested capture and submission rate.</summary>
        private const int FrameRate = 30;

        /// <summary>The time used for monotonically increasing frame timestamps.</summary>
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        /// <summary>The running preview or generation lifetime.</summary>
        private CancellationTokenSource _run;

        /// <summary>The selected desktop camera texture.</summary>
        private WebCamTexture _camera;

        /// <summary>The SDK stream receiving normalized camera frames.</summary>
        private RealtimeMediaStream _local;

        /// <summary>The reusable camera pixel readback buffer.</summary>
        private Color32[] _pixels;

        /// <summary>The reusable upright RGBA submission buffer.</summary>
        private byte[] _rgba;

        /// <summary>The generated I420 textures.</summary>
        private XmaxVideoTexture _output;

        /// <summary>The material displaying the generated video.</summary>
        private Material _material;

        /// <summary>The API key supplied through the environment or the masked input field.</summary>
        private string _key = string.Empty;

        /// <summary>The prompt applied to this session.</summary>
        private string _prompt = "Turn this live camera video into a hand-painted animated portrait, preserving the person's motion and expressions.";

        /// <summary>The current capture or generation status.</summary>
        private string _status = "Ready";

        /// <summary>The earliest time at which the next frame may be submitted.</summary>
        private double _nextFrame;

        /// <summary>Whether a generated texture has been drawn during a repaint.</summary>
        private bool _presented;

        /// <summary>Whether the original camera has been drawn during a repaint.</summary>
        private bool _previewPresented;

        /// <summary>Whether the app is waiting for capture cleanup before quitting.</summary>
        private bool _quitRequested;

        /// <summary>Creates the display material and optionally starts a timed local validation.</summary>
        private void Start()
        {
            Application.wantsToQuit += RequestQuit;
            var shader = Resources.Load<Shader>("DesktopCameraI420");
            if (shader == null || !shader.isSupported)
            {
                _status = "The generated video shader is unavailable.";
                Debug.LogError($"[DesktopCamera] {_status}");
                if (Environment.GetEnvironmentVariable("XMAX_SMOKE_SECONDS") != null)
                    Application.Quit(1);
                return;
            }

            _material = new Material(shader);
            _key = Environment.GetEnvironmentVariable("XMAX_API_KEY") ?? string.Empty;

            if (int.TryParse(
                Environment.GetEnvironmentVariable("XMAX_SMOKE_SECONDS"),
                out var seconds
            ) && seconds > 0)
                _ = RunAsync(
                    _key,
                    _prompt,
                    seconds
                );
        }

        /// <summary>Starts camera capture and closes the SDK session when cancelled.</summary>
        private async Task RunAsync(
            string key,
            string prompt,
            int smokeSeconds = 0
        )
        {
            using var run = new CancellationTokenSource();
            _run = run;
            _presented = false;
            _previewPresented = false;
            var exitCode = 1;
            XmaxRealtimeManager realtime = null;
            try
            {
                var device = SelectCamera();
                _camera = new WebCamTexture(
                    device.name,
                    1280,
                    720,
                    FrameRate
                );
                _status = "Starting camera";
                _camera.Play();
                var deadline = _clock.Elapsed.TotalSeconds + 12;
                while (!_camera.didUpdateThisFrame || _camera.width <= 16 || _camera.height <= 16)
                {
                    run.Token.ThrowIfCancellationRequested();
                    if (_clock.Elapsed.TotalSeconds > deadline)
                        throw new TimeoutException("The camera produced no frames. Check the system camera permission and whether the camera is in use.");
                    await Task.Yield();
                }

                var width = _camera.width & ~1;
                var height = _camera.height & ~1;
                if (_camera.videoRotationAngle % 180 != 0)
                    (width, height) = (height, width);
                Debug.Log($"[DesktopCamera] Camera frame captured ({width}x{height}).");
                _status = "Camera preview";

                if (!string.IsNullOrWhiteSpace(key))
                {
                    var environment = string.Equals(
                        Environment.GetEnvironmentVariable("XMAX_ENVIRONMENT"),
                        "china",
                        StringComparison.OrdinalIgnoreCase
                    ) ? XmaxEnvironment.China : XmaxEnvironment.Global;
                    var client = new XmaxClient(new XmaxConfiguration(
                        key,
                        environment,
                        XmaxLoggerOption.Performance
                    ));
                    realtime = client.CreateRealtimeManager(new RealtimeConfiguration(RealtimeModel.X2_2));
                    realtime.ErrorOccurred += ReportRtcError;
                    _local = realtime.CreateLocalExternalStream(new RealtimeVideoFormat(
                        width,
                        height,
                        FrameRate
                    ));
                    _nextFrame = 0;
                    SubmitCameraFrame();

                    _status = "Starting realtime generation";
                    var remote = await realtime.StartGenerationAsync(
                        _local,
                        new RealtimeContext(prompt),
                        run.Token
                    );
                    _output = new XmaxVideoTexture();
                    _output.Bind(
                        remote.VideoTrack,
                        _material
                    );
                    _status = "Waiting for generated video";
                }

                var stopAt = smokeSeconds > 0
                    ? _clock.Elapsed.TotalSeconds + smokeSeconds
                    : double.PositiveInfinity;
                while (_clock.Elapsed.TotalSeconds < stopAt)
                {
                    run.Token.ThrowIfCancellationRequested();
                    await Task.Yield();
                }

                exitCode = _previewPresented && (string.IsNullOrWhiteSpace(key) || _presented) ? 0 : 1;
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested)
            {
                _status = "Stopped";
            }
            catch (Exception error)
            {
                _status = error.Message;
                Debug.LogError($"[DesktopCamera] {error.GetType().Name}: {error.Message}");
            }
            finally
            {
                ReleaseCapture();
                try
                {
                    if (realtime != null)
                    {
                        realtime.ErrorOccurred -= ReportRtcError;
                        await realtime.CloseAsync();
                    }
                }
                catch (Exception error)
                {
                    Debug.LogError($"[DesktopCamera] Close failed: {error.Message}");
                    exitCode = 1;
                }
                finally
                {
                    _run = null;
                    if (_quitRequested || smokeSeconds > 0)
                        Application.Quit(exitCode);
                }
            }
        }

        /// <summary>Selects a configured camera or prefers a physical built-in camera over virtual ones.</summary>
        private static WebCamDevice SelectCamera()
        {
            var devices = WebCamTexture.devices;
            if (devices.Length == 0)
                throw new InvalidOperationException("No camera was found.");

            var requested = Environment.GetEnvironmentVariable("XMAX_CAMERA_NAME");
            if (!string.IsNullOrEmpty(requested))
            {
                foreach (var device in devices)
                    if (string.Equals(
                        device.name,
                        requested,
                        StringComparison.OrdinalIgnoreCase
                    ))
                        return device;
                throw new InvalidOperationException("The camera selected by XMAX_CAMERA_NAME was not found.");
            }

            foreach (var device in devices)
                if (device.name.IndexOf(
                    "MacBook",
                    StringComparison.OrdinalIgnoreCase
                ) >= 0 || device.name.IndexOf(
                    "FaceTime",
                    StringComparison.OrdinalIgnoreCase
                ) >= 0)
                    return device;

            foreach (var device in devices)
                if (device.isFrontFacing)
                    return device;

            return devices[0];
        }

        /// <summary>Submits fresh camera frames at the chosen rate on Unity's main thread.</summary>
        private void Update()
        {
            if (_local == null || _run.IsCancellationRequested || !_camera.didUpdateThisFrame)
                return;
            if (_clock.Elapsed.TotalSeconds < _nextFrame)
                return;

            try
            {
                SubmitCameraFrame();
            }
            catch (Exception error)
            {
                Debug.LogError($"[DesktopCamera] Camera submission failed: {error.Message}");
                _run.Cancel();
            }
        }

        /// <summary>Converts the camera's texture orientation and submits an even, top-down RGBA frame.</summary>
        private void SubmitCameraFrame()
        {
            var sourceWidth = _camera.width;
            var sourceHeight = _camera.height;
            if (sourceWidth <= 16 || sourceHeight <= 16)
                return;

            var pixelCount = sourceWidth * sourceHeight;
            if (_pixels == null || _pixels.Length != pixelCount)
                _pixels = new Color32[pixelCount];
            _camera.GetPixels32(_pixels);
            var rotation = _camera.videoRotationAngle;
            var rotatedByQuarter = rotation % 180 != 0;
            var width = (rotatedByQuarter ? sourceHeight : sourceWidth) & ~1;
            var height = (rotatedByQuarter ? sourceWidth : sourceHeight) & ~1;
            var count = width * height * 4;
            if (_rgba == null || _rgba.Length != count)
                _rgba = new byte[count];

            // Map upright, top-down coordinates to the source texture's bottom-up pixel layout.
            var top = (sourceHeight - 1) * sourceWidth;
            var down = -sourceWidth;
            if (_camera.videoVerticallyMirrored)
            {
                top = 0;
                down = sourceWidth;
            }

            var origin = top;
            var stepX = 1;
            var stepY = down;
            switch (rotation)
            {
                case 90:
                    origin += (sourceHeight - 1) * down;
                    stepX = -down;
                    stepY = 1;
                    break;
                case 180:
                    origin += (sourceHeight - 1) * down + sourceWidth - 1;
                    stepX = -1;
                    stepY = -down;
                    break;
                case 270:
                    origin += sourceWidth - 1;
                    stepX = down;
                    stepY = -1;
                    break;
            }

            var offset = 0;
            for (var y = 0; y < height; y++)
            {
                var index = origin + y * stepY;
                for (var x = 0; x < width; x++)
                {
                    var pixel = _pixels[index];
                    _rgba[offset++] = pixel.r;
                    _rgba[offset++] = pixel.g;
                    _rgba[offset++] = pixel.b;
                    _rgba[offset++] = byte.MaxValue;
                    index += stepX;
                }
            }

            var now = _clock.Elapsed.TotalSeconds;
            _nextFrame = Math.Max(
                now,
                _nextFrame + 1.0 / FrameRate
            );
            _local.PushVideoFrame(XmaxVideoFrame.CreateRgba(
                _rgba,
                width,
                height,
                timestampMicroseconds: (long)(now * 1_000_000)
            ));
        }

        /// <summary>Draws the session controls, local camera preview, and generated video.</summary>
        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(
                16,
                12,
                Screen.width - 32,
                108
            ));
            GUILayout.BeginHorizontal();
            GUI.enabled = _run == null && _material != null;
            GUILayout.Label(
                "Xmax API key",
                GUILayout.Width(85)
            );
            _key = GUILayout.PasswordField(
                _key,
                '*'
            );
            if (GUILayout.Button("Start camera"))
                _ = RunAsync(
                    _key,
                    _prompt
                );
            GUI.enabled = _run != null && !_run.IsCancellationRequested;
            if (GUILayout.Button("Stop"))
                _run.Cancel();
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUI.enabled = _run == null;
            _prompt = GUILayout.TextField(_prompt);
            GUI.enabled = true;
            GUILayout.Label(_status);
            GUILayout.EndArea();

            if (Event.current.type != EventType.Repaint)
                return;

            var paneWidth = (Screen.width - 48) * 0.5f;
            var paneHeight = Screen.height - 130;
            if (paneWidth <= 0 || paneHeight <= 0)
                return;

            var left = new Rect(
                16,
                112,
                paneWidth,
                paneHeight
            );
            var right = new Rect(
                left.xMax + 16,
                left.y,
                paneWidth,
                paneHeight
            );
            if (_camera != null && _camera.width > 16)
            {
                DrawPreview(left);
                if (!_previewPresented)
                {
                    _previewPresented = true;
                    Debug.Log("[DesktopCamera] Camera preview drawn.");
                }
            }

            if (_output?.Y != null)
            {
                var angle = (int)_output.Rotation;
                _material.SetFloat("_Rotation", angle);
                Graphics.DrawTexture(
                    Fit(
                        right,
                        _output.Y,
                        angle
                    ),
                    _output.Y,
                    _material
                );
                if (!_presented)
                {
                    _presented = true;
                    _status = $"Generating video ({_output.Y.width}x{_output.Y.height})";
                    Debug.Log($"[DesktopCamera] Generated frame drawn ({_output.Y.width}x{_output.Y.height}).");
                }
            }
        }

        /// <summary>Fits a video in its display pane using the upright aspect ratio.</summary>
        private static Rect Fit(
            Rect bounds,
            Texture texture,
            int rotation
        )
        {
            var aspect = rotation % 180 == 0
                ? (float)texture.width / texture.height
                : (float)texture.height / texture.width;
            var width = Mathf.Min(
                bounds.width,
                bounds.height * aspect
            );
            var height = width / aspect;
            return new Rect(
                bounds.center.x - width * 0.5f,
                bounds.center.y - height * 0.5f,
                width,
                height
            );
        }

        /// <summary>Draws the original camera preview with the camera orientation applied.</summary>
        private void DrawPreview(
            Rect bounds
        )
        {
            var angle = _camera.videoRotationAngle;
            var rect = Fit(
                bounds,
                _camera,
                angle
            );
            if (angle % 180 != 0)
                rect = new Rect(
                    rect.center.x - rect.height * 0.5f,
                    rect.center.y - rect.width * 0.5f,
                    rect.height,
                    rect.width
                );

            var matrix = GUI.matrix;
            try
            {
                GUIUtility.RotateAroundPivot(
                    angle,
                    rect.center
                );
                if (_camera.videoVerticallyMirrored)
                    GUIUtility.ScaleAroundPivot(
                        new Vector2(
                            1,
                            -1
                        ),
                        rect.center
                    );
                GUI.DrawTexture(
                    rect,
                    _camera
                );
            }
            finally
            {
                GUI.matrix = matrix;
            }
        }

        /// <summary>Reports session failures and stops capture when realtime becomes unusable.</summary>
        private void ReportRtcError(
            XmaxException error
        )
        {
            Debug.LogError($"[DesktopCamera] {error.Code}: {error.Message}");
            if (error.Severity == XmaxErrorSeverity.Fatal)
                _run?.Cancel();
        }

        /// <summary>Defers exit until capture and the SDK session have been released.</summary>
        private bool RequestQuit()
        {
            if (_run == null)
                return true;
            _quitRequested = true;
            _run.Cancel();
            return false;
        }

        /// <summary>Stops local camera delivery and releases the display textures.</summary>
        private void ReleaseCapture()
        {
            _local = null;
            if (_camera != null)
            {
                _camera.Stop();
                Destroy(_camera);
                _camera = null;
            }

            _output?.Dispose();
            _output = null;
            _pixels = null;
            _rgba = null;
        }

        /// <summary>Unsubscribes from quit requests and releases remaining sample resources.</summary>
        private void OnDestroy()
        {
            Application.wantsToQuit -= RequestQuit;
            _run?.Cancel();
            ReleaseCapture();
            if (_material != null)
                Destroy(_material);
        }
    }
}
