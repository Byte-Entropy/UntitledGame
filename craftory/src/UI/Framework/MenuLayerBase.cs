using Godot;

namespace Craftory.UI;

/*
 * MenuLayerBase
 * Shared CanvasLayer base class for modal UI menus (Inventory, Scanner, World Map, etc.).
 * Centralizes UiMenuStack registration so [Esc] always closes the topmost menu cleanly
 * and mouse capture/release stays consistent without duplicated boilerplate.
 */
public abstract partial class MenuLayerBase : CanvasLayer
{
    protected Control _root = null!;
    protected bool _isOpen;

    public bool IsOpen => _isOpen;

    /*
     * Opens or closes this menu, updates root visibility, registers/unregisters with UiMenuStack,
     * and invokes the OnOpened / OnClosed virtual lifecycle hooks for subclasses.
     */
    public void SetOpen(bool open)
    {
        _isOpen = open;
        if (_root != null) _root.Visible = open;
        if (open)
        {
            UiMenuStack.RegisterOpen(this, () => SetOpen(false));
            OnOpened();
        }
        else
        {
            OnClosed();
            UiMenuStack.RegisterClosed(this);
        }
    }

    /*
     * Called right after the menu becomes visible and registered on UiMenuStack.
     * Override in subclasses to refresh lists, 3D previews, or text fields.
     */
    protected virtual void OnOpened() { }

    /*
     * Called right before unregistering from UiMenuStack when the menu closes.
     * Override in subclasses to cancel in-progress actions (e.g. hand-crafting).
     */
    protected virtual void OnClosed() { }
}
