using System;

namespace BlackCat {
    // Stored IDs stay stable even when the two cat choices are adjacent in the UI.
    internal static class PointerMode {
        internal const int Combined=0, CharmOnly=1, Paused=2, CatOnly=3;
        internal const int NativeOnly=-1; // Temporary fallback. Never written to settings.ini.
        internal static bool HasCat(int mode) { return mode==Combined || mode==CatOnly; }
        internal static bool HasCharm(int mode) { return mode==Combined || mode==CharmOnly; }
    }

    internal enum Intent { Update, Select, Pause, Resume, Retry, Native, Lifecycle }
    internal enum FallbackReason {
        None, WatcherStarting, WatcherFailed, CursorDenied, LayerRecovering,
        TempPaused, SessionEnding, Suspended, CustomCharmFallback
    }

    internal sealed class RuntimeStatus {
        internal readonly long Epoch;
        internal readonly int PreferredMode, EffectiveMode;
        internal readonly FallbackReason Reason;
        internal readonly bool CustomCharmFallback;
        internal RuntimeStatus(long epoch,int preferred,int effective,FallbackReason reason,bool custom) {
            Epoch=epoch;PreferredMode=preferred;EffectiveMode=effective;
            Reason=reason;CustomCharmFallback=custom;
        }
        internal bool Accepts(long newest) { return Epoch>=newest; }
        internal bool Retry {
            get {
                return Reason==FallbackReason.TempPaused || Reason==FallbackReason.CursorDenied ||
                    Reason==FallbackReason.WatcherStarting || Reason==FallbackReason.WatcherFailed ||
                    Reason==FallbackReason.LayerRecovering || CustomCharmFallback;
            }
        }
        internal string Text {
            get {
                string text;
                switch(Reason) {
                    case FallbackReason.WatcherStarting: text="弹性准备中（暂用原生指针）";break;
                    case FallbackReason.WatcherFailed: text="守护进程重试中（原生指针）";break;
                    case FallbackReason.CursorDenied: text=EffectiveMode==2 ? "正在重试还原光标" : "弹性重试中（原生指针）";break;
                    case FallbackReason.LayerRecovering: text="挂件窗口恢复中";break;
                    case FallbackReason.TempPaused: text="临时暂停（已还原光标）";break;
                    case FallbackReason.SessionEnding: text="等待系统结束会话";break;
                    case FallbackReason.Suspended: text="系统暂挂";break;
                    default:
                        text=EffectiveMode==PointerMode.CatOnly ? "仅弹性黑猫" :
                            EffectiveMode==PointerMode.Combined ? "弹性黑猫运行中" :
                            EffectiveMode==PointerMode.CharmOnly ? "仅挂小鱼干" : "已暂停";
                        break;
                }
                return CustomCharmFallback ? text+" · PNG 暂用鱼干" : text;
            }
        }
    }

    internal sealed class Lifecycle {
        internal const int QueryEnd=0x11,End=0x16,Display=0x7e,Lock=0x2b1,Unlock=0x2b2,Suspend=0x2b3,Resume=0x2b4;
        internal bool Ending,Stopping,Rebuild;
        bool locked,sleeping;
        internal bool Suspended { get { return Ending || locked || sleeping; } }
        internal void Handle(int message,IntPtr param) {
            switch(message) {
                case QueryEnd: Ending=true;break;
                case End:
                    if(param!=IntPtr.Zero)Stopping=true;
                    else { Ending=false;Rebuild=true; }
                    break;
                case Display: Rebuild=true;break;
                case Lock: locked=true;break;
                case Unlock: locked=false;Rebuild=true;break;
                case Suspend: sleeping=true;break;
                case Resume: sleeping=false;Rebuild=true;break;
            }
        }
    }

    internal sealed class ModeState {
        internal readonly Lifecycle Session=new Lifecycle();
        internal readonly Backoff LayerRetry=new Backoff(),CursorRetry=new Backoff();
        internal bool TempPaused,CustomCharmFallback,LayerRecovering;
        internal int PreferredMode { get; private set; }
        internal long Epoch { get; private set; }
        internal bool Paused { get { return TempPaused || PreferredMode==2 || Session.Suspended; } }

        internal void Apply(long epoch,int preferred,Intent action,bool fallback) {
            if(epoch<Epoch)return;
            Epoch=epoch;
            PreferredMode=preferred;
            CustomCharmFallback=fallback;
            if(action==Intent.Pause)TempPaused=true;
            else if(action!=Intent.Update)TempPaused=false;
            if(action!=Intent.Update) { CursorRetry.Reset();LayerRetry.Reset(); }
        }
        internal void LayerFailed(double now,CursorSlots slots) {
            if(slots.IsDirty)slots.TryRestore(true);
            LayerRecovering=true;LayerRetry.Fail(now);
        }
        internal void LayerPresented() {
            LayerRecovering=false;LayerRetry.Reset();
        }
        internal bool PresentCursor(CursorSlots slots,int id,Motion motion,Settings frame,double now) {
            if(slots.Present(id,motion,frame,now)) { CursorRetry.Reset();return true; }
            slots.TryRestore(true);
            CursorRetry.Fail(now);
            return false;
        }
        internal int RenderMode(bool catReady) {
            if(catReady || !PointerMode.HasCat(PreferredMode))return PreferredMode;
            return PreferredMode==PointerMode.CatOnly ? PointerMode.NativeOnly : PointerMode.CharmOnly;
        }
        internal RuntimeStatus Status(WatchState watcher,bool restoring,bool denied) {
            int mode=PreferredMode;
            FallbackReason reason=FallbackReason.None;
            if(restoring) { mode=2;reason=FallbackReason.CursorDenied; }
            else if(Session.Suspended) { mode=2;reason=Session.Ending ? FallbackReason.SessionEnding : FallbackReason.Suspended; }
            else if(TempPaused) { mode=2;reason=FallbackReason.TempPaused; }
            else if(mode!=2 && LayerRecovering) { mode=2;reason=FallbackReason.LayerRecovering; }
            else if(PointerMode.HasCat(mode) && (denied || watcher!=WatchState.Ready)) {
                mode=RenderMode(false);
                reason=denied ? FallbackReason.CursorDenied : watcher==WatchState.Starting ?
                    FallbackReason.WatcherStarting : FallbackReason.WatcherFailed;
            }
            bool showFallback=CustomCharmFallback && PointerMode.HasCharm(mode);
            if(reason==FallbackReason.None && showFallback)reason=FallbackReason.CustomCharmFallback;
            return new RuntimeStatus(Epoch,PreferredMode,mode,reason,showFallback);
        }
    }
}
