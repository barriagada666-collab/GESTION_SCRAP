using GestionScrap.Domain.Enums;

namespace GestionScrap.Desktop.Controls;

/// <summary>
/// Clase base para las vistas modulares de pestaña con caché de recarga perezosa, atajos de búsqueda y notificaciones.
/// </summary>
public abstract class ScrapTabControlBase : UserControl
{
    private bool _isDirty = true;
    private bool _hasActivatedOnce;
    private bool _isActivating;

    protected ToolTip Tip { get; } = new()
    {
        AutoPopDelay = 6000,
        InitialDelay = 350,
        ReshowDelay = 200
    };

    public event Action<string>? StatusChanged;
    public event Action? DataChanged;

    public void MarkDirty() => _isDirty = true;

    public virtual Task ActivateAsync(CancellationToken ct = default) => Task.CompletedTask;

    public async Task ActivateOnShowAsync(bool forceRefresh = false, CancellationToken ct = default)
    {
        if (_isActivating)
        {
            return;
        }

        if (!forceRefresh && !_isDirty && _hasActivatedOnce)
        {
            return;
        }

        _isActivating = true;
        try
        {
            await ActivateAsync(ct);
            _isDirty = false;
            _hasActivatedOnce = true;
        }
        finally
        {
            _isActivating = false;
        }
    }

    public virtual void RefreshPermissions()
    {
    }

    public virtual void FocusSearch()
    {
    }

    public virtual void OpenSelectedTicketPdf()
    {
    }

    protected void NotifyStatus(string message) => StatusChanged?.Invoke(message);
    protected void NotifyDataChanged() => DataChanged?.Invoke();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Tip.Dispose();
        }

        base.Dispose(disposing);
    }
}

public sealed record PlantaComboItem(Planta Planta, string Display)
{
    public override string ToString() => Display;
}
