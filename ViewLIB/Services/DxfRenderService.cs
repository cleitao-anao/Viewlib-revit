using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using netDxf;
using netDxf.Entities;

namespace ViewLIB.Services
{
    /// <summary>
    /// Renderiza entidades DXF em uma imagem WPF (BitmapSource) para exibição 2D.
    /// </summary>
    public class DxfRenderService
    {
        /// <summary>
        /// Carrega um arquivo DXF e retorna uma BitmapSource renderizada.
        /// </summary>
        public BitmapSource? RenderDxf(string dxfPath, int width = 1920, int height = 1080)
        {
            try
            {
                var doc = DxfDocument.Load(dxfPath);
                if (doc == null) return null;

                // Coletar todas as entidades
                var entities = doc.Entities.All.ToList();
                if (entities.Count == 0) return null;

                // Calcular bounding box
                double minX = double.MaxValue, minY = double.MaxValue;
                double maxX = double.MinValue, maxY = double.MinValue;
                CalculateBounds(entities, ref minX, ref minY, ref maxX, ref maxY);

                if (minX >= maxX || minY >= maxY) return null;

                // Margem
                double margin = 40;
                double drawW = width - margin * 2;
                double drawH = height - margin * 2;
                double extW = maxX - minX;
                double extH = maxY - minY;
                double scale = Math.Min(drawW / extW, drawH / extH);
                double offsetX = margin + (drawW - extW * scale) / 2.0;
                double offsetY = margin + (drawH - extH * scale) / 2.0;

                // Funções de transformação (DXF Y é invertido no WPF)
                Func<double, double> tx = x => (x - minX) * scale + offsetX;
                Func<double, double> ty = y => height - ((y - minY) * scale + offsetY);

                // Renderizar
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    // Fundo escuro
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(10, 26, 10)), null, new Rect(0, 0, width, height));

                    foreach (var entity in entities)
                    {
                        var pen = GetPen(entity);
                        DrawEntity(dc, entity, pen, tx, ty, scale);
                    }
                }

                var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(visual);
                bmp.Freeze();
                return bmp;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DxfRenderService] Erro: {ex.Message}");
                return null;
            }
        }

        private void CalculateBounds(List<EntityObject> entities, ref double minX, ref double minY, ref double maxX, ref double maxY)
        {
            foreach (var entity in entities)
            {
                switch (entity)
                {
                    case Line line:
                        UpdateBounds(line.StartPoint.X, line.StartPoint.Y, ref minX, ref minY, ref maxX, ref maxY);
                        UpdateBounds(line.EndPoint.X, line.EndPoint.Y, ref minX, ref minY, ref maxX, ref maxY);
                        break;
                    case Circle circle:
                        UpdateBounds(circle.Center.X - circle.Radius, circle.Center.Y - circle.Radius, ref minX, ref minY, ref maxX, ref maxY);
                        UpdateBounds(circle.Center.X + circle.Radius, circle.Center.Y + circle.Radius, ref minX, ref minY, ref maxX, ref maxY);
                        break;
                    case Arc arc:
                        UpdateBounds(arc.Center.X - arc.Radius, arc.Center.Y - arc.Radius, ref minX, ref minY, ref maxX, ref maxY);
                        UpdateBounds(arc.Center.X + arc.Radius, arc.Center.Y + arc.Radius, ref minX, ref minY, ref maxX, ref maxY);
                        break;
                    case Polyline2D poly2d:
                        foreach (var v in poly2d.Vertexes)
                        {
                            UpdateBounds(v.Position.X, v.Position.Y, ref minX, ref minY, ref maxX, ref maxY);
                        }
                        break;
                    case Polyline3D poly3d:
                        foreach (var v in poly3d.Vertexes)
                        {
                            UpdateBounds(v.X, v.Y, ref minX, ref minY, ref maxX, ref maxY);
                        }
                        break;
                    case Ellipse ellipse:
                        double majorR = ellipse.MajorAxis * 0.5;
                        double minorR = ellipse.MinorAxis * 0.5;
                        UpdateBounds(ellipse.Center.X - majorR, ellipse.Center.Y - minorR, ref minX, ref minY, ref maxX, ref maxY);
                        UpdateBounds(ellipse.Center.X + majorR, ellipse.Center.Y + minorR, ref minX, ref minY, ref maxX, ref maxY);
                        break;
                    case netDxf.Entities.Point pt:
                        UpdateBounds(pt.Position.X, pt.Position.Y, ref minX, ref minY, ref maxX, ref maxY);
                        break;
                    case Insert insert:
                        UpdateBounds(insert.Position.X, insert.Position.Y, ref minX, ref minY, ref maxX, ref maxY);
                        try
                        {
                            var exploded = insert.Explode();
                            if (exploded != null)
                            {
                                CalculateBounds(exploded.ToList(), ref minX, ref minY, ref maxX, ref maxY);
                            }
                        }
                        catch { }
                        break;
                    case Spline spline:
                        foreach (var cp in spline.ControlPoints)
                        {
                            UpdateBounds(cp.X, cp.Y, ref minX, ref minY, ref maxX, ref maxY);
                        }
                        break;
                }
            }
        }

        private static void UpdateBounds(double x, double y, ref double minX, ref double minY, ref double maxX, ref double maxY)
        {
            if (x < minX) minX = x;
            if (y < minY) minY = y;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
        }

        private void DrawEntity(DrawingContext dc, EntityObject entity, Pen pen, Func<double, double> tx, Func<double, double> ty, double scale)
        {
            switch (entity)
            {
                case Line line:
                    dc.DrawLine(pen,
                        new System.Windows.Point(tx(line.StartPoint.X), ty(line.StartPoint.Y)),
                        new System.Windows.Point(tx(line.EndPoint.X), ty(line.EndPoint.Y)));
                    break;

                case Circle circle:
                    dc.DrawEllipse(null, pen,
                        new System.Windows.Point(tx(circle.Center.X), ty(circle.Center.Y)),
                        circle.Radius * scale,
                        circle.Radius * scale);
                    break;

                case Arc arc:
                    DrawArc(dc, pen, arc, tx, ty, scale);
                    break;

                case Polyline2D poly2d:
                    DrawPolyline2D(dc, pen, poly2d, tx, ty);
                    break;

                case Polyline3D poly3d:
                    DrawPolyline3D(dc, pen, poly3d, tx, ty);
                    break;

                case Ellipse ellipse:
                    double majorR = ellipse.MajorAxis * 0.5 * scale;
                    double minorR = ellipse.MinorAxis * 0.5 * scale;
                    dc.DrawEllipse(null, pen,
                        new System.Windows.Point(tx(ellipse.Center.X), ty(ellipse.Center.Y)),
                        majorR, minorR);
                    break;

                case netDxf.Entities.Point pt:
                    dc.DrawEllipse(pen.Brush, null,
                        new System.Windows.Point(tx(pt.Position.X), ty(pt.Position.Y)),
                        2, 2);
                    break;

                case Insert insert:
                    try
                    {
                        var exploded = insert.Explode();
                        if (exploded != null)
                        {
                            foreach (var sub in exploded)
                            {
                                var subPen = GetPen(sub);
                                DrawEntity(dc, sub, subPen, tx, ty, scale);
                            }
                        }
                    }
                    catch { }
                    break;

                case Spline spline:
                    DrawSpline(dc, pen, spline, tx, ty);
                    break;
            }
        }

        private void DrawArc(DrawingContext dc, Pen pen, Arc arc, Func<double, double> tx, Func<double, double> ty, double scale)
        {
            double r = arc.Radius * scale;
            double startAngle = arc.StartAngle * Math.PI / 180.0;
            double endAngle = arc.EndAngle * Math.PI / 180.0;
            if (endAngle < startAngle) endAngle += 2 * Math.PI;

            var cx = tx(arc.Center.X);
            var cy = ty(arc.Center.Y);

            int segments = Math.Max(16, (int)((endAngle - startAngle) / (Math.PI / 32)));
            var points = new List<System.Windows.Point>();
            for (int i = 0; i <= segments; i++)
            {
                double angle = startAngle + (endAngle - startAngle) * i / segments;
                double px = cx + r * Math.Cos(angle);
                double py = cy - r * Math.Sin(angle);
                points.Add(new System.Windows.Point(px, py));
            }

            for (int i = 0; i < points.Count - 1; i++)
                dc.DrawLine(pen, points[i], points[i + 1]);
        }

        private void DrawPolyline2D(DrawingContext dc, Pen pen, Polyline2D poly, Func<double, double> tx, Func<double, double> ty)
        {
            var verts = poly.Vertexes.ToList();
            if (verts.Count < 2) return;

            for (int i = 0; i < verts.Count - 1; i++)
            {
                dc.DrawLine(pen,
                    new System.Windows.Point(tx(verts[i].Position.X), ty(verts[i].Position.Y)),
                    new System.Windows.Point(tx(verts[i + 1].Position.X), ty(verts[i + 1].Position.Y)));
            }

            if (poly.IsClosed && verts.Count > 2)
            {
                dc.DrawLine(pen,
                    new System.Windows.Point(tx(verts[^1].Position.X), ty(verts[^1].Position.Y)),
                    new System.Windows.Point(tx(verts[0].Position.X), ty(verts[0].Position.Y)));
            }
        }

        private void DrawPolyline3D(DrawingContext dc, Pen pen, Polyline3D poly, Func<double, double> tx, Func<double, double> ty)
        {
            var verts = poly.Vertexes;
            if (verts.Count < 2) return;

            for (int i = 0; i < verts.Count - 1; i++)
            {
                dc.DrawLine(pen,
                    new System.Windows.Point(tx(verts[i].X), ty(verts[i].Y)),
                    new System.Windows.Point(tx(verts[i + 1].X), ty(verts[i + 1].Y)));
            }

            if (poly.IsClosed && verts.Count > 2)
            {
                dc.DrawLine(pen,
                    new System.Windows.Point(tx(verts[^1].X), ty(verts[^1].Y)),
                    new System.Windows.Point(tx(verts[0].X), ty(verts[0].Y)));
            }
        }

        private void DrawSpline(DrawingContext dc, Pen pen, Spline spline, Func<double, double> tx, Func<double, double> ty)
        {
            var points = spline.ControlPoints.ToList();
            if (points.Count < 2) return;

            for (int i = 0; i < points.Count - 1; i++)
            {
                dc.DrawLine(pen,
                    new System.Windows.Point(tx(points[i].X), ty(points[i].Y)),
                    new System.Windows.Point(tx(points[i + 1].X), ty(points[i + 1].Y)));
            }
        }

        private static Pen GetPen(EntityObject entity)
        {
            var color = MapAciColor(entity.Color);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            var pen = new Pen(brush, 1.0);
            pen.Freeze();
            return pen;
        }

        /// <summary>
        /// Mapeia uma cor ACI (AutoCAD Color Index) para uma cor WPF.
        /// </summary>
        private static Color MapAciColor(AciColor aciColor)
        {
            if (aciColor == null || aciColor.IsByLayer || aciColor.IsByBlock)
                return Color.FromRgb(168, 213, 186); // Verde pastel padrão

            try
            {
                var rgb = aciColor.ToColor();
                var c = Color.FromRgb(rgb.R, rgb.G, rgb.B);
                // Se a cor for muito escura, usar verde pastel
                if (c.R < 30 && c.G < 30 && c.B < 30)
                    return Color.FromRgb(168, 213, 186);
                // Se for branca, usar um tom claro esverdeado
                if (c.R > 240 && c.G > 240 && c.B > 240)
                    return Color.FromRgb(200, 230, 210);
                return c;
            }
            catch
            {
                return Color.FromRgb(168, 213, 186);
            }
        }
    }
}
