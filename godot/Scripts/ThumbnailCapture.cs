// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 649: a small picture of what the player sees, for a save to show when it is loaded. The scene is drawn a second time into a thumbnail-sized
/// <see cref="SubViewport"/> that shares the main viewport's 3D world through a copy of the current camera, so the picture has no interface in it, the screen never
/// flickers (nothing is hidden), and the picture is already the small size. The read-back is the one frame's work; the PNG encode and the file write run on a
/// worker thread (the encode of even a small picture is a visible hitch on the main thread, plan 391).
/// </summary>
public static class ThumbnailCapture
{
    /// <summary>The width of a thumbnail; the height follows the window's aspect.</summary>
    public const int Width = 320;

    /// <summary>Pictures asked for and not yet on disk (the harness waits for this to reach zero).</summary>
    public static int Pending => System.Threading.Volatile.Read(ref _pending);

    private static int _pending;

    /// <summary>Plan 670: the plain backdrop of a craft picture, a muted blue (#3d6a99 to #1f3550, contrasting with grey craft) grading from the top to the bottom.</summary>
    public static readonly Color BackdropTop = new(0.239f, 0.416f, 0.600f), BackdropBottom = new(0.122f, 0.208f, 0.314f);

    /// <summary>The paths written so far this run (the harness reports them).</summary>
    public static readonly List<string> Written = new();

    /// <summary>
    /// Draws the main viewport's 3D scene as seen from its current camera and writes it to <paramref name="pngPath"/> a few frames later. Returns false (nothing
    /// will be written) when there is no camera. Never throws.
    /// </summary>
    public static bool Request(Node host, string pngPath, Transform3D? pose = null, uint? onlyLayer = null)
    {
        try
        {
            var main = host.GetViewport();
            var source = main?.GetCamera3D();
            if (main is null || source is null || !GodotObject.IsInstanceValid(source))
                return false;
            var size = main.GetVisibleRect().Size;
            var aspect = size.X > 1f && size.Y > 1f ? size.Y / size.X : 9f / 16f;
            var thumb = new Vector2I(Width, Math.Max(1, (int)Math.Round(Width * (double)aspect)));
            var view = new SubViewport
            {
                Name = "ThumbnailView",
                Size = thumb,
                World3D = main.World3D,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
                RenderTargetClearMode = SubViewport.ClearMode.Always,
                TransparentBg = false,
                HandleInputLocally = false,
                AudioListenerEnable3D = false,
                Msaa3D = Viewport.Msaa.Disabled,
                GuiDisableInput = true,
            };
            var camera = new Camera3D
            {
                Projection = source.Projection,
                Fov = source.Fov,
                Size = source.Size,
                Near = source.Near,
                Far = source.Far,
                KeepAspect = source.KeepAspect,
                CullMask = source.CullMask,
                Environment = source.Environment,
                Attributes = source.Attributes,
                Current = true,
            };
            if (onlyLayer is { } layer)
            {
                // Plan 670: a craft picture shows the craft alone, over a plain graded backdrop (a quad behind the craft), lit by the
                // editor's own light plus a flat ambient.
                camera.CullMask = layer;
                camera.Environment = new Godot.Environment
                {
                    BackgroundMode = Godot.Environment.BGMode.Color,
                    BackgroundColor = BackdropTop,
                    AmbientLightSource = Godot.Environment.AmbientSource.Color,
                    AmbientLightColor = new Color(0.62f, 0.66f, 0.72f),
                    AmbientLightEnergy = 0.7f,
                    ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled,
                };
                // The backdrop is an unlit vertex-coloured quad that fills the view, hung on the camera near its far plane (a canvas layer behind the 3D picture did not show the craft).
                var distance = source.Far * 0.9f;
                var halfHeight = distance * Mathf.Tan(Mathf.DegToRad(source.Fov) * 0.5f);
                var halfWidth = halfHeight * thumb.X / thumb.Y;
                var st = new SurfaceTool();
                st.Begin(Mesh.PrimitiveType.Triangles);
                Vector3[] corner = { new(-halfWidth, halfHeight, 0), new(halfWidth, halfHeight, 0), new(halfWidth, -halfHeight, 0), new(-halfWidth, -halfHeight, 0) };
                Color[] shade = { BackdropTop, BackdropTop, BackdropBottom, BackdropBottom };
                foreach (var i in new[] { 0, 1, 2, 0, 2, 3 })
                {
                    st.SetColor(shade[i]);
                    st.AddVertex(corner[i]);
                }
                camera.AddChild(new MeshInstance3D
                {
                    Name = "Backdrop",
                    Mesh = st.Commit(),
                    Layers = layer,
                    Position = new Vector3(0, 0, -distance),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
                });
            }
            view.AddChild(camera);
            host.AddChild(view);
            camera.GlobalTransform = pose ?? source.GlobalTransform;
            System.Threading.Interlocked.Increment(ref _pending);
            Finish(host, view, pngPath);
            return true;
        }
        catch (Exception ex)
        {
            GD.PushWarning("[Periapsis.Godot] thumbnail request failed: " + ex.Message);
            return false;
        }
    }

    private static async void Finish(Node host, SubViewport view, string pngPath)
    {
        Image? image = null;
        try
        {
            // The viewport renders once at the end of the next frame; read it the frame after.
            var rendering = RenderingServer.Singleton;
            await host.ToSignal(rendering, RenderingServer.SignalName.FramePostDraw);
            await host.ToSignal(rendering, RenderingServer.SignalName.FramePostDraw);
            image = view.GetTexture().GetImage();
        }
        catch (Exception ex)
        {
            GD.PushWarning("[Periapsis.Godot] thumbnail read failed: " + ex.Message);
        }
        finally
        {
            if (GodotObject.IsInstanceValid(view))
                view.QueueFree();
        }
        if (image is null || image.IsEmpty())
        {
            System.Threading.Interlocked.Decrement(ref _pending);
            return;
        }
        image.Convert(Image.Format.Rgb8);
        // The image is this task's own copy now; the worker encodes and writes it, then renames so a reader never sees half a file.
        _ = Task.Run(() =>
        {
            try
            {
                var directory = Path.GetDirectoryName(Path.GetFullPath(pngPath));
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);
                var temp = pngPath + ".tmp";
                var error = image.SavePng(temp);
                if (error != Error.Ok)
                    return;
                File.Move(temp, pngPath, overwrite: true);
                lock (Written)
                    Written.Add(pngPath);
            }
            catch (Exception ex)
            {
                GD.PushWarning("[Periapsis.Godot] thumbnail write failed: " + ex.Message);
            }
            finally
            {
                System.Threading.Interlocked.Decrement(ref _pending);
            }
        });
    }

    /// <summary>A texture from a thumbnail file, or null when it is missing or unreadable (a picture is optional, so a bad one is just not shown).</summary>
    public static Texture2D? Load(string? pngPath)
    {
        if (string.IsNullOrEmpty(pngPath) || !File.Exists(pngPath))
            return null;
        try
        {
            var image = Image.LoadFromFile(pngPath);
            return image is null || image.IsEmpty() ? null : ImageTexture.CreateFromImage(image);
        }
        catch
        {
            return null;
        }
    }
}
