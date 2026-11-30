using System;

namespace FACM.Presentation.Glass
{
    // UI-thread-only ownership of one deferred suspension per hidden visibility episode.
    internal sealed class UnifiedWorkspaceIdleBrowser
    {
        internal enum Completion { None, Resume, QueueAgain }
        private bool _visible, _queued, _pending, _stopped;
        private long _generation, _attempted = -1;

        internal void VisibilityChanged(bool visible)
        {
            if (_stopped || _visible == visible) return;
            _visible = visible;
            _generation++;
        }

        internal bool TryQueue()
        {
            if (_stopped || _visible || _queued || _pending || _attempted == _generation) return false;
            _queued = true;
            return true;
        }

        internal void CancelQueued() { _queued = false; }

        internal bool TryBegin(bool eligible, out long generation)
        {
            generation = _generation;
            if (!_queued) return false;
            _queued = false;
            if (_stopped || _visible || !eligible || _pending || _attempted == _generation) return false;
            _pending = true;
            _attempted = generation;
            return true;
        }

        internal Completion Complete(long generation)
        {
            if (!_pending || _attempted != generation) return Completion.None;
            _pending = false;
            if (_stopped) return Completion.None;
            if (_visible) return Completion.Resume;
            return _generation != generation ? Completion.QueueAgain : Completion.None;
        }

        internal void Stop()
        {
            _stopped = true;
            _queued = false;
        }

        internal static void ValidateForSmokeTest()
        {
            var idle = new UnifiedWorkspaceIdleBrowser();
            idle.VisibilityChanged(true);
            Require(!idle.TryQueue());
            idle.VisibilityChanged(false);
            Require(idle.TryQueue() && !idle.TryQueue());
            Require(idle.TryBegin(true, out var first));
            Require(!idle.TryQueue());
            idle.VisibilityChanged(true);
            Require(idle.Complete(first) == Completion.Resume);
            idle.VisibilityChanged(false);
            Require(idle.TryQueue());
            Require(idle.TryBegin(true, out var second));
            Require(idle.Complete(second) == Completion.None && !idle.TryQueue());
            idle.VisibilityChanged(true);
            idle.VisibilityChanged(false);
            Require(idle.TryQueue());
            Require(idle.TryBegin(true, out var third));
            idle.VisibilityChanged(true);
            idle.VisibilityChanged(false);
            Require(idle.Complete(third) == Completion.QueueAgain && idle.TryQueue());
            idle.VisibilityChanged(true);
            Require(!idle.TryBegin(true, out _) && !idle.TryQueue());
            idle.VisibilityChanged(false);
            Require(idle.TryQueue() && !idle.TryBegin(false, out _) && idle.TryQueue());
            Require(idle.TryBegin(true, out var last));
            idle.Stop();
            Require(idle.Complete(last) == Completion.None && !idle.TryQueue());
        }

        private static void Require(bool valid)
        {
            if (!valid) throw new InvalidOperationException("Workspace idle browser lifecycle failed.");
        }
    }
}
