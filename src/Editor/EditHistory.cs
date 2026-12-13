using System;
using System.Collections.Generic;

namespace LumenGlassStudio.Editor
{
    internal sealed class EditHistory
    {
        private const int UndoLimit = 32;
        private readonly List<ProjectDocument> revisions = new List<ProjectDocument>();
        private ProjectDocument saved;
        private int index;

        internal EditHistory() { Reset(new ProjectDocument()); }

        internal ProjectDocument Current { get { return revisions[index]; } }
        // Project loads and undo/redo can revisit the exact same shape references.
        // A desktop projection is tied to the editing revision in which it was made.
        internal long Revision { get; private set; }
        internal bool Dirty { get { return !ReferenceEquals(saved, Current); } }
        internal bool CanUndo { get { return index > 0; } }
        internal bool CanRedo { get { return index + 1 < revisions.Count; } }

        internal void Reset(ProjectDocument document)
        {
            document.Validate();
            revisions.Clear();
            revisions.Add(document);
            index = 0;
            saved = document;
            Revision++;
        }

        internal void Commit(ProjectDocument document)
        {
            document.Validate();
            revisions.RemoveRange(index + 1, revisions.Count - index - 1);
            revisions.Add(document);
            if (revisions.Count > UndoLimit + 1)
                revisions.RemoveAt(0);
            index = revisions.Count - 1;
            Revision++;
        }

        internal void Undo() { if (CanUndo) { index--; Revision++; } }
        internal void Redo() { if (CanRedo) { index++; Revision++; } }
        internal void MarkSaved() { saved = Current; }
    }

    // Future native presenter consumes a detached document snapshot in paint order.
    // A zero target means free-floating; a nonzero target is a session-local HWND.
    internal interface IOverlayPresenter
    {
        void Present(ProjectDocument snapshot, IntPtr targetWindow);
    }
}
