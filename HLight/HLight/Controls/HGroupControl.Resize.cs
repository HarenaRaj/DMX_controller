using HLight.Services;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Taille du groupe : poignée dans le coin bas-droit (glisser pour agrandir, double-clic pour
    /// revenir à la taille par défaut). La taille est enregistrée dans le show (une étape d'Annuler).
    /// La liste des LED et les pages de scènes suivent la taille du groupe.
    /// WinForms met le groupe à l'échelle de la police de la fenêtre après sa création (parfois
    /// en plusieurs fois) : la taille enregistrée est appliquée une fois le groupe affiché, et la
    /// taille par défaut est mesurée à ce moment-là.
    /// </summary>
    public partial class HGroupControl
    {
        private const int GripSize = 14;

        // Taille par défaut à l'écran, mesurée à l'affichage : aussi la largeur minimale
        // (les boutons de l'en-tête sont placés pour cette largeur)
        private Size? _defaultSize;
        // Hauteur ajoutée par défaut quand le groupe affiche aussi sa partie Mouvements (une page d'onglet)
        private int _movementExtraHeight;
        private ResizeGrip _grip;

        private void setupResize()
        {
            DeleteGroupButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            _grip = new ResizeGrip(this);
            Controls.Add(_grip);
            _grip.BringToFront();
            placeGrip();
            Resize += (s, e) => placeGrip();
            // Après les mises à l'échelle de WinForms (boucle de messages)
            HandleCreated += (s, e) => BeginInvoke((Action)(() =>
            {
                if (!IsDisposed) applyGroupSize();
            }));

            LedTabPage.Layout += (s, e) => layoutLedTab();
        }

        /// <summary>Taille enregistrée du groupe (sinon taille par défaut). Sans effet avant l'affichage.</summary>
        private void applyGroupSize()
        {
            if (!IsHandleCreated) return;
            if (_defaultSize == null)
            {
                _defaultSize = Size;
                _movementExtraHeight = SceneTabPage.ClientSize.Height;
            }

            var size = Group != null && Group.Width > 0 && Group.Height > 0
                ? clampSize(new Size(Group.Width, Group.Height))
                : defaultGroupSize();
            if (Size != size) Size = size;
            matchMovementScale();
        }

        /// <summary>Taille par défaut ; plus haute avec des parties Lyres (une page d'onglet par partie).</summary>
        private Size defaultGroupSize()
        {
            var size = _defaultSize ?? Size;
            // Une liste de plus par partie Lyres affichée
            return new Size(size.Width, size.Height + _movementExtraHeight * _shownPartCount);
        }

        /// <summary>Largeur au moins celle par défaut ; hauteur au moins les deux tiers (en-tête, onglets, colonne OFF).</summary>
        private Size clampSize(Size size)
        {
            var minimum = _defaultSize.HasValue ? defaultGroupSize() : Size;
            return new Size(Math.Max(minimum.Width, size.Width), Math.Max(minimum.Height * 2 / 3, size.Height));
        }

        private void placeGrip()
        {
            if (_grip == null) return;
            _grip.Location = new Point(ClientSize.Width - GripSize - SelectionBorderWidth,
                ClientSize.Height - GripSize - SelectionBorderWidth);
        }

        /// <summary>Liste des LED : toute la place de l'onglet.</summary>
        private void layoutLedTab()
        {
            var page = LedTabPage.ClientSize;
            var width = Math.Max(120, page.Width - LedPanel.Left - 6);
            var height = Math.Max(40, page.Height - LedPanel.Top - 6);
            var bounds = new Rectangle(LedPanel.Left, LedPanel.Top, width, height);
            if (LedPanel.Bounds != bounds) LedPanel.Bounds = bounds;
        }

        /// <summary>Double-clic sur la poignée : taille par défaut, oubliée du show.</summary>
        private void resetGroupSize()
        {
            if (_defaultSize.HasValue) Size = defaultGroupSize();
            saveGroupSize(reset: true);
        }

        /// <summary>Fin du glisser de la poignée : la nouvelle taille est enregistrée dans le show.</summary>
        private void saveGroupSize(bool reset)
        {
            if (Group == null || _groupRepository == null) return;
            if (reset)
            {
                _groupRepository.UpdateSize(Group.Key, 0, 0);
                Group.Width = Group.Height = 0;
            }
            else
            {
                _groupRepository.UpdateSize(Group.Key, Width, Height);
                Group.Width = Width;
                Group.Height = Height;
            }
        }

        /// <summary>Poignée de redimensionnement (points en diagonale).</summary>
        private sealed class ResizeGrip : Control
        {
            private readonly HGroupControl _owner;
            private Point _startMouse;
            private Size _startSize;
            private bool _dragging;

            public ResizeGrip(HGroupControl owner)
            {
                _owner = owner;
                // Fond plein de la couleur des onglets : un fond transparent montrerait celle du groupe
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer, true);
                Size = new Size(GripSize, GripSize);
                Cursor = Cursors.SizeNWSE;
                Hints.Set(this, "Glisser pour redimensionner le groupe · double-clic : taille par défaut");
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left || ShowLock.Refuse("redimensionner le groupe")) return;
                _dragging = true;
                _startMouse = Cursor.Position;
                _startSize = _owner.Size;
                Capture = true;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (!_dragging) return;
                var mouse = Cursor.Position;
                var size = _owner.clampSize(new Size(_startSize.Width + mouse.X - _startMouse.X,
                    _startSize.Height + mouse.Y - _startMouse.Y));
                if (_owner.Size != size) _owner.Size = size;
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (!_dragging) return;
                _dragging = false;
                Capture = false;
                if (_owner.Size != _startSize) _owner.saveGroupSize(reset: false);
            }

            protected override void OnMouseDoubleClick(MouseEventArgs e)
            {
                base.OnMouseDoubleClick(e);
                if (e.Button != MouseButtons.Left || ShowLock.Refuse("redimensionner le groupe")) return;
                _owner.resetGroupSize();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(ThemeManager.Palette.Surface);
                // Six points en triangle, comme les poignées de Windows
                using (var brush = new SolidBrush(ThemeManager.Palette.MutedText))
                {
                    for (int row = 0; row < 3; row++)
                    {
                        for (int column = 2 - row; column < 3; column++)
                        {
                            e.Graphics.FillRectangle(brush, 2 + column * 4, 2 + row * 4, 2, 2);
                        }
                    }
                }
            }
        }
    }
}
