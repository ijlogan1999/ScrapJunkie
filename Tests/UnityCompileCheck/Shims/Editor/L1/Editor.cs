// Unity 6 editor API missing from the 2021.1 NuGet UnityEditor.dll, signatures copied from UnityCsReference 6000.3.9f1
// and verified against it on every run.
using System;
using UnityEngine;

namespace UnityEditor
{
    // Editor/Mono/GUI/IApplyRevertPropertyContextMenuItemProvider.cs
    public interface IApplyRevertPropertyContextMenuItemProvider
    {
        bool TryGetRevertMethodForFieldName(SerializedProperty property, out Action<SerializedProperty> revertMethod);
        bool TryGetApplyMethodForFieldName(SerializedProperty property, out Action<SerializedProperty> applyMethod);
        string GetSourceTerm();
        string GetSourceName(Component comp);
    }

    // Editor/Mono/Undo/Undo.bindings.cs
    public struct UndoRedoInfo
    {
        public string undoName;
        public int undoGroup;
        public bool isRedo { get => false; set { } }
    }
}
