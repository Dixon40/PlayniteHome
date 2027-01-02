using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    // Die einzige Stelle, an der Home etwas in Playnites Datenbank schreibt: Favorit und Status,
    // immer nur fuer ein Spiel und nur auf einen Klick
    internal partial class HomeView
    {
        private const string StarShape = "M10,1.5 L12.5,7 L18.5,7.7 L14,11.8 L15.3,17.8 L10,14.7 L4.7,17.8 L6,11.8 L1.5,7.7 L7.5,7 Z";
        private static readonly Brush StarGold = Gold();

        private static Brush Gold()
        {
            var brush = new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x3D));
            brush.Freeze();
            return brush;
        }

        private void InitGameEdit()
        {
            Find<Button>("DetailStar").Click += (x, e) => Run(() => ToggleFavorite(detailId));
            Find<Button>("StoreInfoStar").Click += (x, e) => Run(() =>
            {
                if (storeInfoGame != null)
                {
                    ToggleFavorite(storeInfoGame.Id);
                }
            });
            Find<Button>("DetailStatus").Click += (x, e) => Run(OpenStatusMenu);
        }

        private static string StarTip(Game game)
        {
            return Loc.T(game.Favorite ? "LOCPH_Favorite" : "LOCPH_NoFavorite");
        }

        private void ShowStar(string name, Game game)
        {
            var button = Find<Button>(name);
            ShowPart(name, settings.Options.EditGames);
            var star = new Path { Data = Geometry.Parse(StarShape), Width = 20, Height = 20, StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round };
            if (game.Favorite)
            {
                star.Fill = StarGold;
                star.Stroke = StarGold;
            }
            else
            {
                star.Fill = Brushes.Transparent; // auch die Mitte ist anklickbar
                star.SetResourceReference(Shape.StrokeProperty, "PhText");
            }

            button.Content = star;
            button.ToolTip = StarTip(game);
        }

        // Stern und Status in den Spieldetails
        private void ShowGameEdit(Game game)
        {
            ShowStar("DetailStar", game);
            ShowPart("DetailStatus", settings.Options.EditGames);
            var button = Find<Button>("DetailStatus");
            var arrow = new Path { Data = Geometry.Parse("M0,0 L8,0 L4,5 Z"), Margin = new Thickness(8, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            arrow.SetResourceReference(Shape.FillProperty, "PhText");
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(new TextBlock { Text = StatusName(game.CompletionStatusId) });
            label.Children.Add(arrow);
            button.Content = label;
            button.ToolTip = Loc.T("LOCPH_StatusTip");
        }

        // Playnites mitgelieferte Status heissen in jeder Sprache englisch. Uebersetzt wird nur die Anzeige.
        private static readonly string[] StandardStatuses =
            { "Not Played", "Played", "Playing", "Beaten", "Completed", "On Hold", "Abandoned", "Plan to Play" };

        private string StatusName(Guid id)
        {
            var status = id == Guid.Empty ? null : api.Database.CompletionStatuses.Get(id);
            if (status == null)
            {
                return Loc.T("LOCPH_StatusNone");
            }

            return StandardStatuses.Contains(status.Name) ? Loc.T("LOCPH_Status" + status.Name.Replace(" ", "")) : status.Name;
        }

        private void OpenStatusMenu()
        {
            var game = api.Database.Games.Get(detailId);
            if (game == null)
            {
                return;
            }

            var items = new List<Guid> { Guid.Empty };
            items.AddRange(api.Database.CompletionStatuses.Where(s => s != null).Select(s => s.Id).OrderBy(s => StatusName(s), StringComparer.CurrentCultureIgnoreCase));
            var id = game.Id;
            OpenChoiceMenu(Find<Button>("DetailStatus"), items, StatusName, s => s == game.CompletionStatusId, s => SetStatus(id, s));
        }

        private void ToggleFavorite(Guid id)
        {
            var game = api.Database.Games.Get(id);
            if (game == null || !settings.Options.EditGames)
            {
                return;
            }

            var before = game.Favorite;
            ChangeGame(game, () => game.Favorite = !before, () => game.Favorite = before);
        }

        private void SetStatus(Guid id, Guid status)
        {
            var game = api.Database.Games.Get(id);
            if (game == null || !settings.Options.EditGames || game.CompletionStatusId == status)
            {
                return;
            }

            var before = game.CompletionStatusId;
            ChangeGame(game, () => game.CompletionStatusId = status, () => game.CompletionStatusId = before);
        }

        private void ChangeGame(Game game, Action change, Action undo)
        {
            change();
            try
            {
                api.Database.Games.Update(game);
            }
            catch
            {
                undo(); // Anzeige und Datenbank bleiben gleich
                throw;
            }

            var games = api.Database.Games.Where(g => !g.Hidden).ToList();
            BuildRows(games, true);
            ShowTotals(games);
            LoadNextUp(games);
            if (Find<FrameworkElement>("Overlay").Visibility == Visibility.Visible && detailId == game.Id)
            {
                ShowDetailInfo(game);
            }
        }
    }
}
