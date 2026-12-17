// Unity 6 engine API that the 2021.3 NuGet reference modules lack, hand-copied (signatures only) from
// UnityCsReference tag 6000.3.9f1. Every declaration here is checked against that source on every run
// (UCC2001 if the real source does not declare it). No behaviour: bodies are placeholders.
// Why these: the URP 17.3 / Core RP / Input System / uGUI package sources need them in their declarations.
using System;
using System.Collections.Generic;
using Unity.Collections;

namespace UnityEngine.Rendering
{
    // Runtime/Export/Graphics/IRenderPipelineGraphicsSettings.cs
    public interface IRenderPipelineGraphicsSettings
    {
        int version { get; }
        bool isAvailableInPlayerBuild => false;
        void Reset() { }
    }

    // Runtime/Export/Graphics/IRenderPipelineResources.cs
    public interface IRenderPipelineResources : IRenderPipelineGraphicsSettings { }

    public enum SearchType { ProjectPath, BuiltinPath, BuiltinExtraPath, ShaderName }

    [AttributeUsage(AttributeTargets.Field, Inherited = true)]
    public abstract class ResourcePathsBaseAttribute : Attribute
    {
        public SearchType location { get; private set; }
        public string[] paths { get; private set; }
        public bool isField { get; private set; }
        protected ResourcePathsBaseAttribute(string[] paths, bool isField, SearchType location) { }
    }

    public sealed class ResourcePathAttribute : ResourcePathsBaseAttribute
    {
        public ResourcePathAttribute(string path, SearchType location = SearchType.ProjectPath) : base(null, true, location) { }
    }

    public sealed class ResourcePathsAttribute : ResourcePathsBaseAttribute
    {
        public ResourcePathsAttribute(string[] paths, SearchType location = SearchType.ProjectPath) : base(paths, false, location) { }
    }

    public sealed class ResourceFormattedPathsAttribute : ResourcePathsBaseAttribute
    {
        public ResourceFormattedPathsAttribute(string pathFormat, int rangeMin, int rangeMax, SearchType location = SearchType.ProjectPath) : base(null, false, location) { }
    }

    // Runtime/Export/Graphics/SupportedOnRenderPipeline.cs
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
    public class SupportedOnRenderPipelineAttribute : Attribute
    {
        public enum SupportedMode { Unsupported, Supported, SupportedByBaseClass }
        public Type[] renderPipelineTypes { get; }
        public SupportedOnRenderPipelineAttribute(Type renderPipeline) { }
        public SupportedOnRenderPipelineAttribute(params Type[] renderPipeline) { }
        public bool isSupportedOnCurrentPipeline => false;
    }

    // Runtime/Export/RenderPipeline/RendererList.bindings.cs (Unity 6 moved it out of RendererUtils)
    public struct RendererList
    {
        public bool isValid => false;
        public static readonly RendererList nullRendererList;
    }

    public struct RendererListParams : IEquatable<RendererListParams>
    {
        public static readonly RendererListParams Invalid;
        public CullingResults cullingResults;
        public DrawingSettings drawSettings;
        public FilteringSettings filteringSettings;
        public ShaderTagId tagName;
        public bool isPassTagName;
        public NativeArray<ShaderTagId>? tagValues;
        public NativeArray<RenderStateBlock>? stateBlocks;
        public RendererListParams(CullingResults cullingResults, DrawingSettings drawSettings, FilteringSettings filteringSettings) : this() { }
        public bool Equals(RendererListParams other) => false;
    }

    // Runtime/Export/RenderPipeline/RenderPipeline.cs: in Unity 6 neither Render overload is abstract.
    internal abstract class RenderPipeline__Patch
    {
        protected virtual void Render(ScriptableRenderContext context, Camera[] cameras) { }
        protected virtual void Render(ScriptableRenderContext context, List<Camera> cameras) { }
        protected virtual void ProcessRenderRequests<RequestData>(ScriptableRenderContext context, Camera camera, RequestData renderRequest) { }
        protected internal virtual bool IsRenderRequestSupported<RequestData>(Camera camera, RequestData data) { return false; }
        protected internal virtual bool IsPreviewSupported(Camera camera, out string reason) { reason = null; return true; }
        public static bool SupportsRenderRequest<RequestData>(Camera camera, RequestData data) => false;
        public static void SubmitRenderRequest<RequestData>(Camera camera, RequestData data) { }
    }

    // Runtime/Export/RenderPipeline/RenderPipelineAsset.cs
    internal abstract class RenderPipelineAsset__Patch
    {
        public virtual Type pipelineType => null;
        public virtual string renderPipelineShaderTag => null;
        protected virtual void EnsureGlobalSettings() { }
        public virtual Shader defaultSpeedTree9Shader => null;
        [Obsolete("This property is obsolete. Use pipelineType instead. #from(23.2)", false)]
        protected internal virtual Type renderPipelineType => null;
    }
}

namespace UnityEngine
{
    // Runtime/Export/RenderPipeline/RenderingLayerMask.bindings.cs
    public struct RenderingLayerMask
    {
        public static RenderingLayerMask defaultRenderingLayerMask { get; }
        public static implicit operator uint(RenderingLayerMask mask) => 0;
        public static implicit operator RenderingLayerMask(uint intVal) => default;
        public static implicit operator int(RenderingLayerMask mask) => 0;
        public static implicit operator RenderingLayerMask(int intVal) => default;
        public uint value { get => 0; set { } }
        public static string RenderingLayerToName(int layer) => null;
        public static int NameToRenderingLayer(string layerName) => 0;
        public static uint GetMask(params string[] renderingLayerNames) => 0;
        public static int GetDefinedRenderingLayerCount() => 0;
        public static int GetLastDefinedRenderingLayerIndex() => 0;
        public static uint GetDefinedRenderingLayersCombinedMaskValue() => 0;
        public static string[] GetDefinedRenderingLayerNames() => null;
        public static int[] GetDefinedRenderingLayerValues() => null;
        public static int GetRenderingLayerCount() => 0;
    }

    // Runtime/Export/Scripting/UnityEngineObject.bindings.cs
    public struct EntityId : IEquatable<EntityId>, IComparable<EntityId>
    {
        public static EntityId None => default;
        public override bool Equals(object obj) => false;
        public bool Equals(EntityId other) => false;
        public int CompareTo(EntityId other) => 0;
        public static bool operator ==(EntityId left, EntityId right) => false;
        public static bool operator !=(EntityId left, EntityId right) => false;
        public override int GetHashCode() => 0;
        public bool IsValid() => false;
        public static implicit operator int(EntityId entityId) => 0;
        public static implicit operator EntityId(int intValue) => default;
    }
}

namespace UnityEngine.Categorization
{
    // Runtime/Export/Scripting/Categorize.cs
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
    public sealed class ElementInfoAttribute : Attribute
    {
        public int Order { get; set; }
        public string Name { get; set; }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
    public sealed class CategoryInfoAttribute : Attribute
    {
        public int Order { get; set; }
        public string Name { get; set; }
    }
}

namespace UnityEngine.Analytics
{
    // Modules/UnityAnalyticsCommon/Public/UnityAnalyticsCommon.cs
    public interface IAnalytic
    {
        public interface IData { }
        bool TryGatherData(out IData data, out Exception error);
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true)]
    public class AnalyticInfoAttribute : Attribute
    {
        public int version { get; }
        public string vendorKey { get; }
        public string eventName { get; }
        public AnalyticInfoAttribute(string eventName, string vendorKey = "", int version = 1, int maxEventsPerHour = 1000, int maxNumberOfElements = 1000) { }
    }
}
