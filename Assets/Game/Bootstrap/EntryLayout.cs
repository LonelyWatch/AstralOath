using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Bootstrap
{
    // Stable AOT presentation owner. Only responsive startup areas are tracked;
    // the records contain semantic roles, never old anchor ranges or snapshots.
    [AddComponentMenu("")]
    internal sealed class EntryLayout : MonoBehaviour
    {
        internal enum Role
        {
            Auto, Stretch, BottomPoint, InputViewport, Logo, TitleText, Version, Login, LoginKey,
            LoginDialog, RegisterDialog, AuthBusy, RealmDialog, DialogTitle, DialogDivider,
            AccountLabel, PasswordLabel, EmailLabel, CodeLabel,
            AccountInput, PasswordInput, EmailInput, CodeInput,
            SendCode, AuthMessage, AuthBack, RegisterOpen, AuthSubmit, AuthWaiting,
            RealmName, RealmDivider, RealmSelect, RealmBack,
            PatchStrip, UpperEdge, LowerEdge, PatchTitle, PatchDivider,
            CheckingMessage, CheckingStatus, DownloadQuestion, DownloadSize, WifiNote,
            VerificationNote, DownloadCancel, DownloadAccept, ImportPackage,
            DownloadStatus, DownloadRate, DownloadPercent, DownloadTrack,
            RestartMessage, RestartQuit, ForceMessage, RequiredVersion, ForceQuit,
            FailureMessage, FailureBack, FailureRetry, ButtonLabel, RealmControl, RealmIcon, RealmCaption, RealmCircle
        }
        readonly struct Item
        {
            internal readonly RectTransform Rect;
            internal readonly Role Profile;
            internal Item(RectTransform rect, Role profile) { Rect = rect; Profile = profile; }
        }
        readonly List<Item> items = new List<Item>();
        RectTransform safe;
        Vector2 rootSize = new Vector2(-1, -1), safeSize = new Vector2(-1, -1);
        bool writing;

        internal void Watch(RectTransform value) { safe = value; Reflow(); }
        internal void Add(RectTransform rect, string name, Role profile)
        {
            if (profile == Role.Auto) profile = For(name);
            if (profile == Role.Stretch) { Fill(rect, Vector2.zero, Vector2.zero); return; }
            if (profile == Role.InputViewport) { Fill(rect, new Vector2(14, 4), new Vector2(-14, -4)); return; }
            if (profile == Role.BottomPoint)
            {
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0);
                rect.anchoredPosition = rect.sizeDelta = Vector2.zero; return;
            }
            items.Add(new Item(rect, profile)); Apply(rect, profile);
        }
        internal void Forget(Transform page) => items.RemoveAll(x => !x.Rect || x.Rect == page || x.Rect.IsChildOf(page));
        internal void Refresh(RectTransform rect)
        {
            foreach (var item in items) if (item.Rect == rect) { Apply(rect, item.Profile); return; }
        }
        void OnEnable() => Reflow();
        void OnRectTransformDimensionsChange() => Reflow();
        void LateUpdate()
        {
            if (((RectTransform)transform).rect.size != rootSize || (safe && safe.rect.size != safeSize)) Reflow();
        }
        void OnDestroy() => items.Clear();
        void Reflow()
        {
            if (writing) return;
            var root = (RectTransform)transform;
            if (root.rect.width <= 0 || root.rect.height <= 0 || (safe && (safe.rect.width <= 0 || safe.rect.height <= 0))) return;
            writing = true;
            try
            {
                // Creation order is parent before child; no hierarchy, layout
                // element, canvas rebuild or animation clock is introduced.
                items.RemoveAll(x => !x.Rect);
                foreach (var item in items) Apply(item.Rect, item.Profile);
                rootSize = root.rect.size; safeSize = safe ? safe.rect.size : Vector2.zero;
            }
            finally { writing = false; }
        }
        internal static Role LabelFor(string key)
        {
            switch (key)
            {
                case "entry.account": return Role.AccountLabel;
                case "entry.password": return Role.PasswordLabel;
                case "entry.email": return Role.EmailLabel;
                case "entry.code": return Role.CodeLabel;
                default: throw new ArgumentOutOfRangeException(nameof(key));
            }
        }
        static Role For(string name)
        {
            switch (name)
            {
                case "Startup screen": case "Background matte": case "Title background":
                case "Startup safe area": case "Startup page": case "Modal dimmer":
                case "Download clip": case "Download fill": case "Tap to start":
                case "Input text": case "Placeholder": return Role.Stretch;
                case "StartGlow": case "Start prompt": return Role.BottomPoint;
                case "Input viewport": return Role.InputViewport;
                case "Title logo": return Role.Logo;
                case "Client version": return Role.Version;
                case "Login": return Role.Login;
                case "Login key": return Role.LoginKey;
                case "Login dialog": return Role.LoginDialog;
                case "Registration dialog": return Role.RegisterDialog;
                case "Authentication pending": return Role.AuthBusy;
                case "Realm selection": return Role.RealmDialog;
                case "Dialog title": return Role.DialogTitle;
                case "Dialog divider": return Role.DialogDivider;
                case "entry.account": return Role.AccountInput;
                case "entry.password": return Role.PasswordInput;
                case "entry.email": return Role.EmailInput;
                case "entry.code": return Role.CodeInput;
                case "Send code": return Role.SendCode;
                case "Authentication result": return Role.AuthMessage;
                case "Return from account form": return Role.AuthBack;
                case "Open registration": return Role.RegisterOpen;
                case "Submit account form": return Role.AuthSubmit;
                case "Authentication pending text": return Role.AuthWaiting;
                case "Realm name": return Role.RealmName;
                case "Realm divider": return Role.RealmDivider;
                case "Select realm": return Role.RealmSelect;
                case "Back from realm selection": return Role.RealmBack;
                case "Update strip": return Role.PatchStrip;
                case "Upper edge": return Role.UpperEdge;
                case "Lower edge": return Role.LowerEdge;
                case "Patch title": return Role.PatchTitle;
                case "Patch divider": return Role.PatchDivider;
                case "Checking message": return Role.CheckingMessage;
                case "Checking status": return Role.CheckingStatus;
                case "Download question": return Role.DownloadQuestion;
                case "Download size": return Role.DownloadSize;
                case "Wi-Fi note": return Role.WifiNote;
                case "Verification note": return Role.VerificationNote;
                case "Cancel download": return Role.DownloadCancel;
                case "Accept download": return Role.DownloadAccept;
                case "Import package": return Role.ImportPackage;
                case "Download status": return Role.DownloadStatus;
                case "Download throughput": return Role.DownloadRate;
                case "Download percentage": return Role.DownloadPercent;
                case "Download track": return Role.DownloadTrack;
                case "Restart instructions": return Role.RestartMessage;
                case "Quit after hot update": return Role.RestartQuit;
                case "QQ update instruction": return Role.ForceMessage;
                case "Required version": return Role.RequiredVersion;
                case "Exit on mandatory update": return Role.ForceQuit;
                case "Failure message": return Role.FailureMessage;
                case "Back after failure": return Role.FailureBack;
                case "Retry after failure": return Role.FailureRetry;
                case "Button label": return Role.ButtonLabel;
                default: throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown startup layout role.");
            }
        }
        static void Apply(RectTransform r, Role profile)
        {
            var p = r.parent as RectTransform;
            if (!p || p.rect.width <= 0 || p.rect.height <= 0) return;
            // These are the existing startup area's responsive column/row
            // recipes, evaluated against its current positive parent. All
            // controls themselves use a standard centre/edge/stretch anchor.
            switch (profile)
            {
                case Role.Logo: Area(r, .30f, .463f, .70f, .638f); break;
                case Role.TitleText: Area(r, .25f, .45f, .75f, .65f); break;
                case Role.Version: Area(r, 0, .956f, .63f, 1, 24, 0, -8, 0); break;
                case Role.Login: Area(r, .39f, .790f, .61f, .871f); break;
                case Role.LoginKey: Area(r, .05f, .16f, .20f, .84f); break;
                case Role.LoginDialog: Area(r, .27f, .235f, .73f, .765f); break;
                case Role.RegisterDialog: Area(r, .27f, .135f, .73f, .865f); break;
                case Role.AuthBusy: Area(r, .30f, .31f, .70f, .69f); break;
                case Role.RealmDialog: Area(r, .27f, .255f, .73f, .745f); break;
                case Role.DialogTitle: Area(r, .08f, .025f, .92f, .169f); break;
                case Role.DialogDivider: Area(r, .05f, .156f, .95f, .19f, thin: Thin(r)); break;
                case Role.AccountLabel: Field(r, .205f, .315f, true); break;
                case Role.PasswordLabel: Field(r, .345f, .455f, true); break;
                case Role.EmailLabel: Field(r, .485f, .595f, true); break;
                case Role.CodeLabel: Field(r, .625f, .735f, true); break;
                case Role.AccountInput: Field(r, .205f, .315f, false); break;
                case Role.PasswordInput: Field(r, .345f, .455f, false); break;
                case Role.EmailInput: Field(r, .485f, .595f, false); break;
                case Role.CodeInput: Area(r, .32f, .625f, .65f, .735f); break;
                case Role.SendCode: Area(r, .67f, .625f, .93f, .735f); break;
                case Role.AuthMessage:
                    bool registration = p.name == global::AstralOath.Client.Core.NodeLabel.Format("Registration dialog");
                    Area(r, .08f, registration ? .738f : .515f, .92f, registration ? .827f : .65f); break;
                case Role.AuthBack: Area(r, .08f, .839f, .31f, .951f); break;
                case Role.RegisterOpen: Area(r, .355f, .839f, .645f, .951f); break;
                case Role.AuthSubmit: Area(r, .69f, .839f, .92f, .951f); break;
                case Role.AuthWaiting: Area(r, .08f, .34f, .92f, .74f); break;
                case Role.RealmName: Area(r, .11f, .365f, .56f, .66f); break;
                case Role.RealmDivider: Area(r, .61f, .385f, .612f, .64f); break;
                case Role.RealmSelect: Area(r, .715f, .435f, .925f, .595f); break;
                case Role.RealmBack: Area(r, .385f, .765f, .615f, .925f); break;
                case Role.RealmControl:
                    r.anchorMin = r.anchorMax = Vector2.right;
                    r.pivot = new Vector2(.5f, 0);
                    r.sizeDelta = new Vector2(300, 128);
                    r.anchoredPosition = new Vector2(-210, 22);
                    break;
                case Role.RealmIcon: case Role.RealmCircle:
                    r.anchorMin = r.anchorMax = new Vector2(.5f, .5f);
                    r.pivot = new Vector2(.5f, .5f);
                    r.sizeDelta = profile == Role.RealmIcon ? new Vector2(38, 38) : new Vector2(76, 76);
                    r.anchoredPosition = new Vector2(0, 18);
                    break;
                case Role.RealmCaption:
                    r.anchorMin = r.anchorMax = new Vector2(.5f, 0);
                    r.sizeDelta = new Vector2(290, 34);
                    r.anchoredPosition = new Vector2(0, 17);
                    break;
                case Role.PatchStrip:
                    r.anchorMin = new Vector2(0, .5f); r.anchorMax = new Vector2(1, .5f);
                    r.sizeDelta = new Vector2(0, p.rect.height * ((1 - .145f) - (1 - .855f)));
                    r.anchoredPosition = Vector2.zero; break;
                case Role.UpperEdge: Area(r, 0, 0, 1, .004f); break;
                case Role.LowerEdge: Area(r, 0, .996f, 1, 1); break;
                case Role.PatchTitle: Area(r, .20f, .041f, .80f, .134f); break;
                case Role.PatchDivider: Area(r, .367f, .147f, .633f, .172f, thin: Thin(r)); break;
                case Role.CheckingMessage: Area(r, .24f, .220f, .76f, .330f); break;
                case Role.CheckingStatus: Area(r, .24f, .432f, .76f, .560f); break;
                case Role.DownloadQuestion: Area(r, .21f, .21f, .79f, .405f); break;
                case Role.DownloadSize: Area(r, .25f, .458f, .75f, .546f); break;
                case Role.WifiNote: Area(r, .25f, .538f, .75f, .603f); break;
                case Role.VerificationNote: Area(r, .25f, .66f, .75f, .761f); break;
                case Role.DownloadCancel: Area(r, .217f, .812f, .355f, .930f); break;
                case Role.ImportPackage: Area(r, .366f, .812f, .602f, .930f); break;
                case Role.DownloadAccept: Area(r, .613f, .812f, .783f, .930f); break;
                case Role.FailureBack: Area(r, .342f, .812f, .490f, .930f); break;
                case Role.FailureRetry: Area(r, .510f, .812f, .658f, .930f); break;
                case Role.DownloadStatus: Area(r, .22f, .829f, .78f, .884f); break;
                case Role.DownloadRate: Area(r, .217f, .878f, .63f, .921f); break;
                case Role.DownloadPercent: Area(r, .65f, .878f, .783f, .921f); break;
                case Role.DownloadTrack: Area(r, .217f, .918f, .783f, .928f); break;
                case Role.RestartMessage: Area(r, .19f, .28f, .81f, .68f); break;
                case Role.RestartQuit: case Role.ForceQuit: Area(r, .417f, .806f, .583f, .927f); break;
                case Role.ForceMessage: Area(r, .20f, .245f, .80f, .445f); break;
                case Role.RequiredVersion: Area(r, .22f, .46f, .78f, .63f); break;
                case Role.FailureMessage: Area(r, .185f, .26f, .815f, .70f); break;
                case Role.ButtonLabel: Area(r, .06f, .04f, .94f, .96f); break;
                default: throw new ArgumentOutOfRangeException(nameof(profile));
            }
        }
        static void Field(RectTransform r, float top, float bottom, bool label) => Area(r, label ? .075f : .32f, top, label ? .315f : .93f, bottom);
        static bool Thin(RectTransform r) { var image = r.GetComponent<Image>(); return image && !image.sprite; }
        static void Fill(RectTransform r, Vector2 lower, Vector2 upper)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.sizeDelta = upper - lower; r.anchoredPosition = (lower + upper) * .5f;
        }
        static void Area(RectTransform r, float left, float top, float right, float bottom,
            float insetLeft = 0, float insetBottom = 0, float insetRight = 0, float insetTop = 0, bool thin = false)
        {
            Rect p = ((RectTransform)r.parent).rect;
            Vector2 lower = new Vector2(p.xMin + p.width * left + insetLeft, p.yMin + p.height * (1 - bottom) + insetBottom);
            Vector2 upper = new Vector2(p.xMin + p.width * right + insetRight, p.yMin + p.height * (1 - top) + insetTop);
            Vector2 size = upper - lower;
            r.anchorMin = r.anchorMax = new Vector2(.5f, .5f);
            r.sizeDelta = thin ? new Vector2(size.x, 1.5f) : size;
            r.anchoredPosition = (lower + upper) * .5f - p.center;
        }
    }
}
