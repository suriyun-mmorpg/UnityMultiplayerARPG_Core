using Insthync.DevExtension;
using UnityEngine;
using UnityEngine.Events;

[System.Serializable]
public class UIBaseEvent : UnityEvent<UIBase>
{

}

public partial class UIBase : MonoBehaviour
{
    public bool hideOnAwake = false;
    public bool moveToLastSiblingOnShow = false;
    public GameObject root;
    public UnityEvent onShow = new UnityEvent();
    public UnityEvent onHide = new UnityEvent();
    public UIBaseEvent onShowWithObject = new UIBaseEvent();
    public UIBaseEvent onHideWithObject = new UIBaseEvent();
    public System.Action<UIBase> overrideShow;
    public System.Action<UIBase> overrideHide;
    public System.Func<UIBase, bool> overrideIsVisible;

    private bool _isAwaken;
    /// <summary>
    /// Set when <see cref="Show"/> is called before this UI's <c>Awake</c> has run, and
    /// <c>Awake</c> has not run as part of that call. <c>Awake</c> then treats the UI as
    /// one that starts shown instead of applying <see cref="hideOnAwake"/>.
    ///
    /// Unity doesn't define the order in which objects that load together get their
    /// <c>Awake</c>, so a parent can show a child that hasn't woken yet. If the child is
    /// already switched on, <see cref="Show"/> finds it visible and returns, and its
    /// <c>Awake</c> would hide it straight after, with nothing to show it again. A child
    /// under a parent that is still switched off has the same problem: its <c>Awake</c>
    /// waits until the parent is switched on.
    /// </summary>
    private bool _shownBeforeAwake;

    public GameObject CacheRoot
    {
        get
        {
            CacheComponents();
            return root;
        }
    }

    public bool AlreadyCachedComponents { get; private set; }

    protected virtual void Awake()
    {
        if (_isAwaken)
            return;
        _isAwaken = true;

        bool hide = hideOnAwake && !_shownBeforeAwake;
        _shownBeforeAwake = false;

        // Force call events
        bool isVisible = IsVisible();
        if (hide && !isVisible)
            CallHideEvents();
        else if (!hide && isVisible)
            CallShowEvents();

        if (hide)
            Hide();
        else
            Show();
    }

    protected virtual void OnDestroy()
    {
        root = null;
        onShow?.RemoveAllListeners();
        onShow = null;
        onHide?.RemoveAllListeners();
        onHide = null;
        onShowWithObject?.RemoveAllListeners();
        onShowWithObject = null;
        onHideWithObject?.RemoveAllListeners();
        onHideWithObject = null;
    }

    protected virtual void CacheComponents()
    {
        if (AlreadyCachedComponents)
            return;
        if (root == null)
            root = gameObject;
        AlreadyCachedComponents = true;
    }

    public virtual bool IsVisible()
    {
        if (overrideIsVisible != null)
            return overrideIsVisible.Invoke(this);
        return CacheRoot.activeSelf;
    }

    public virtual void Show()
    {
        if (IsVisible())
        {
            // Switched on but not awake yet: Awake is still to come and must not hide it.
            if (!_isAwaken)
                _shownBeforeAwake = true;
            return;
        }
        // Switching it on runs Awake now if its parents are on, and Awake hides it again
        // when hideOnAwake is set. That's why the root is switched on a second time below.
        if (!_isAwaken)
            CacheRoot.SetActive(true);
        CacheComponents();
        if (overrideShow != null)
            overrideShow.Invoke(this);
        else
            CacheRoot.SetActive(true);
        if (moveToLastSiblingOnShow)
            CacheRoot.transform.SetAsLastSibling();
        // Still not awake: a parent is switched off, and Awake runs when it comes on.
        if (!_isAwaken)
            _shownBeforeAwake = true;
        CallShowEvents();
    }

    private void CallShowEvents()
    {
        onShow.Invoke();
        onShowWithObject.Invoke(this);
        OnShow();
        this.InvokeInstanceDevExtMethods("Show");
    }

    public virtual void OnShow()
    {

    }

    public virtual void Hide()
    {
        // A Hide before Awake cancels a Show before it.
        if (!_isAwaken)
            _shownBeforeAwake = false;
        if (!IsVisible())
            return;
        if (!_isAwaken)
            CacheRoot.SetActive(true);
        CacheComponents();
        if (overrideHide != null)
            overrideHide.Invoke(this);
        else
            CacheRoot.SetActive(false);
        CallHideEvents();
    }

    private void CallHideEvents()
    {
        onHide.Invoke();
        onHideWithObject.Invoke(this);
        OnHide();
        this.InvokeInstanceDevExtMethods("Hide");
    }

    public virtual void OnHide()
    {

    }

    public void SetVisible(bool isVisible)
    {
        if (!isVisible && IsVisible())
            Hide();
        if (isVisible && !IsVisible())
            Show();
    }

    public void Toggle()
    {
        if (IsVisible())
            Hide();
        else
            Show();
    }
}
