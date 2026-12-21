// ScreenshotToolbarIcons.cs - Snipaste-style vector icons for the M2 screenshot toolbar.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace DshGlobalSelection
{
    internal static class ScreenshotToolbarIcons
    {

        // 64x64 alpha mask traced from Snipaste's marker (highlighter) icon; shown as brush fill via OpacityMask.
        private const string MarkerMaskBase64 =
            "iVBORw0KGgoAAAANSUhEUgAAAEAAAABACAYAAACqaXHeAAAI10lEQVR4nOWb929WdRTGn/v2Ygtlq8gSxEVQlhtxQ8UJ4krUaOIv" +
            "Gv8mY4iJGhdqUGLUOHChgpTiVlRw4JaC2Ba6rjnJ5yTHm9d39X077Elu2r7vHd9zznOeM763SZZlGs9S0DiXgsa5FDTOpaBxLqlG" +
            "hyQcJs7K2XgxQCKpicNkUNLAcBkgGeE0aMpn45UDEp4/ojyUjAAC8rFuMl3SPEkTJf0l6Q9+9odrsv8LBxRCrJtSLZIuk3SXpJMk" +
            "fSDpRUkdko6Ea/z8MWuAhJ9RkRmSzpN0u6Q7+OxPSc3Dtah0mONdKG/HZEkXS7pb0nV8d0jSHknfSOoJ0PdjTBog4YienynpQkm3" +
            "SLpB0lRJnwH9VyUdIP6L8cWYM0Ah/G6KTEL5eyStQfm9kh6RtFXS9xgrypg0QMLC8zFvyt8q6WZY/7CkjyR9KekH2F+NJr/4gEbH" +
            "vcPYPL9K0r2SNqB8N2z/u6SzJV0i6TjOL+Agv35MhsBgiPkLJN1G3JuS+yR9COufKGklRjBvvy+pU9KxYIyGEGHaIMLLguci269D" +
            "+R8lbQL6S4Pyp2I0S4MvSTqK8nZN71gwgALjW0MzDdhvJNXZ319IekbSZkm/oZQZYRGF0A1kACuC2kGCGaIhSEjVOLHFLsfzbSj/" +
            "laSHJT0v6Tsgvh2FzWDrOa+N66dIepmaoCFISOt1o8DYA7S2SyRdj+ePh+33gICfUUpwwDZgb4qtlTRX0o3c72+44lAjkJCqvj29" +
            "k95svHkzytvnn9DkGNz7JL0eFLKfb6FsRpaYHpAwuVFISFVfSfDkEha/mLxu0P+WbLACI5hRdkg6iCIHCYfJKLlmCEiIqTNrpAGS" +
            "XMFjnd3pki6F1S22d3EUYHszzhmhE3TPirrAkTBYIxJi/ZEvxOpuAPEwJ7EWlLwCRv8Bhbbz90xQMQ+270PZdhCgOiAhYy0VSar6" +
            "VpMnSLpI0rn8bXX9Tnr8FggvxbNTc559BQTUioS+wEHZcBog46ctYqGkZShnsf8psX+Y450ybD9UJLi0UGrbeV2lJktpHVrcQZSf" +
            "D/xP4ZyP8b4xv8tfpLwjJdi+WiTE820drVSUJ4dGy5BXtLlKazRAvNkAjc7ZkN9JVG8G+93A1J8zwHfvlvFsJUhYjyLdGPow3ea5" +
            "jNgW02YfKGIA1csACYuYSeyvBuJ7McDnwLMpN+vvAQmVerYUEpqoGNsJQWu4rsYRb3CvYmsesgHEjQp4ZAVd3VGqvb1BgaZwrqeu" +
            "QzUiYQrnt1FwreX8+RhgA2RsXt/PfeJ6/yVplQrHAmOQ62cAf8vtQnErcH79D4P1BhjWioQuvl+LstZlnkMfcQJh9igN14Hg9YF6" +
            "hEATrNrP76fT7s4L8fg+Sjn0Y3qqFQmdXOu9QyuKmbFmcQiFX5D0GGuJjhuoBwLSEM/TaXcvQ4GvSXUdwUtR8VqRMAUk2D3FtR1k" +
            "nGWEniDCJyQ9Se9RVtIqlfeFZyzKGPdy4N8L6X0aNjTS/4i9apBgbC/Q9SH3tjpjgaQ5/N7LkOV1YO+ed2cN2QBJuJlPbGxD4yZG" +
            "XWKWv4NWNypaalurHBJuIq7X5dj+ZDZS1mEII7unJG0h77uU3WVOK1RexHzGNWfy8GuI/Z+x/rsUO9FYpSSPhD6Q4Gxvz76SlHYl" +
            "95xLoXMnxvmVsngL3GMyIRRpGooBEhYXYbSQ2LwWAhQ5fwsQ7crt9VdSl2co74ixVPoesO8jHOaQ31eSeaYFtn8653kvfcs+O61g" +
            "cW4IL3fb8PwSoLqTDY1dIfabKlxATKtuZM8cvzAunw3KjgcJdjjbb0V5c0De89lQ9gWSXD/dRJq5lEprFQ2HFTyPA8FDOWUqUd4n" +
            "SRMwcFKEtLoJq9jw/A3b+2Q5er6qjZS0xHcO/YwFzof4zgN+Gcy7jZ+iJzhaJvbifp8bOMo0IH4iKFtFlmnByD+RajdDuq5H2eFH" +
            "tQaIMoFFTQ+oSWg54z3K7eK4x32AYfEdxbfOfKZwJoaYQYbYBde8Sc3h4qipekaYlvguy018DtDdnQERNZOOruf7faFQ8QFpVqR9" +
            "doLyz2dwGMLOYntsNfsEYnS+j/riNQxgg5aaYr5SA2SBkSewiM9RbAWtZjMZ4X7q7wdZqIjnYzkDpCFGXebhbff4ItjekCVGam+T" +
            "FtvZSzByrJrtqzVAPv/7vG8Sivt3rcB0A/nYvdOTi80BCh7ROs+ijF0Osa4K5WwnDdVXDFV2UPZGxZvDuhryklQSmh5RlKwB7m1U" +
            "X9F4fYy+nsshoTUMLfxvqx+uIowW4vEm7vEJ3d4uEPc7xHckh5y6vTiRlvjOH2IhcBrK30gl5tLPwicSFhtzSOgKz5lDbN+GEY1Q" +
            "hWe/R/ndVHOfBaM5D9k6VGGFWbMBkmDZfh5shcj5sPPssIgCnovMb4Z6AIhvCky9iG3xjcwOpuDVnXi8g3M7OTyEXCLJ1XWHOC2T" +
            "/yeh1EoIK84BfbzkjN8LTyxG2YPUCGJwcTc7Qv14ezsE9wExH8VfnfXc3rC3RNIin0WPtkJWC1DODZSvID1buNg19+HxfoznfcN2" +
            "BhbbYHXzeF7yMB+xd4RSKrPJOc8XW1Ss/5vJDna4HMTbz5PPo9e9DHZvN/S9oGoM0A8ZdYcxmFdxsVdQCImjKJS/tzUuz8LwMaUJ" +
            "Io1zg2F7fzct8lksXnp4e2svJFjsDU73vKjT2zHCAnJ7D6y+Gc93h2c73wzb6/HlDJDlSuBuuq35DEC8WCkmvaSwh4D7arhgPwXN" +
            "nlxqi2gaMUmLfDYYENBPIbKboWRC/p4EzAfxcCeFy1YmQ8doYedSFH0X+MOVrms+b8Tr8oWwwBbGUBcQCp7LuyliOiC4L3jxSRio" +
            "mXNiydrw11/r+f8CSW4kNg0DLMUAXRhgD7V7rNr8HT/VMCIbVf8wkeQWPRXlvbvryf1zQ7FrRq0kFf7HiJe9peI27gD7pLfhr7sP" +
            "57/MJBXO+fLv62i0Kl/tzpAXP+7ZqKzHdrEdoFEtaZXnFxti+udjUtIarhmzyhaTfwDJ5jLIJjSOxwAAAABJRU5ErkJggg==";

        public static FrameworkElement Make(string name, Brush brush, double size)
        {
            Canvas canvas = new Canvas();
            canvas.Width = 16;
            canvas.Height = 16;
            switch (name)
            {
                case "capture-mode":
                    AddStroke(canvas, "M2 6 V2 H6 M10 2 H14 V6 M14 10 V14 H10 M6 14 H2 V10 M11 8 A3 3 0 1 1 5 8 A3 3 0 1 1 11 8", brush, 1.5);
                    break;
                case "video-mode":
                    AddStroke(canvas, "M2.5 3.5 H9 Q10.5 3.5 10.5 5 V11 Q10.5 12.5 9 12.5 H2.5 Q1 12.5 1 11 V5 Q1 3.5 2.5 3.5 Z M10.5 7 L15 4.5 V11.5 L10.5 9 Z", brush, 1.5);
                    break;
                case "speaker":
                case "speaker-muted":
                    AddStroke(canvas, "M1 6 H3.8 L8 2.8 V13.2 L3.8 10 H1 Z", brush, 1.4);
                    AddStroke(canvas, name == "speaker" ? "M10.5 5.6 Q13 8 10.5 10.4 M12.8 3.2 Q17 8 12.8 12.8" : "M10.5 6 L14.5 10 M14.5 6 L10.5 10", brush, 1.4);
                    break;
                case "mic":
                case "mic-muted":
                    AddStroke(canvas, "M5.5 3.6 A2.5 2.5 0 0 1 10.5 3.6 V7.2 A2.5 2.5 0 0 1 5.5 7.2 Z M3 7.5 A5 5 0 0 0 13 7.5 M8 12.5 V15", brush, 1.4);
                    if (name == "mic-muted") AddStroke(canvas, "M1.4 1.6 L14.6 14.4", brush, 1.6);
                    break;
                case "shape":
                    AddStroke(canvas, "M2 3 H9.2 V10.2 H2 Z M14 9.9 A4 4 0 1 1 6 9.9 A4 4 0 1 1 14 9.9 Z", brush, 1.35);
                    break;
                case "arrow":
                    // Slightly larger than the original zigzag so it balances with the other toolbar icons.
                    ScaleTransform arrowScale = new ScaleTransform(1.10, 1.10, 8, 8);
                    AddStroke(canvas, "M2.4 12.8 L12.4 3.6 M9.2 3.6 H12.4 V6.8", brush, 1.5).RenderTransform = arrowScale;
                    break;
                case "rectangle":
                    AddStroke(canvas, "M2.7 3.3 H13.3 V12.7 H2.7 Z", brush, 1.55);
                    break;
                case "ellipse":
                    AddStroke(canvas, "M13.3 8 A5.3 4.8 0 1 1 2.7 8 A5.3 4.8 0 1 1 13.3 8 Z", brush, 1.55);
                    break;
                case "fill-shape":
                    AddStroke(canvas, "M13.3 8 A5.3 4.8 0 1 1 2.7 8 A5.3 4.8 0 1 1 13.3 8 Z", brush, 1.35);
                    AddStroke(canvas, "M4.9 5.7 L10.3 11.1 M6.2 4.2 L11.6 9.6 M3.9 7.2 L9.1 12.4 M8.1 4.7 L11.6 8.2 M4.1 9.3 L7.4 12.6", brush, 0.85);
                    break;
                case "line":
                    AddStroke(canvas, "M2.6 12.0 L13.4 4.0", brush, 1.6);
                    break;
                case "pencil":
                    AddStroke(canvas, "M2.6 13.4 L3.8 9.8 L10.6 3.0 L13.0 5.4 L6.2 12.2 Z M9.6 4.0 L12.0 6.4", brush, 1.45);
                    break;
                case "marker":
                    // Snipaste screenshot-derived marker silhouette (transparent alpha mask; tinted by brush).
                    AddAlphaMask(canvas, MarkerMaskBase64, brush, 1.08);
                    break;
                case "mosaic":
                    // Slightly smaller than the first M4.1 icon so it balances with marker/pin.
                    ScaleTransform mosaicScale = new ScaleTransform(0.90, 0.90, 8, 8);
                    AddFill(canvas, "M2 2 H7.2 V7.2 H2 Z", brush).RenderTransform = mosaicScale;
                    AddFill(canvas, "M8.8 8.8 H14 V14 H8.8 Z", brush).RenderTransform = mosaicScale;
                    AddStroke(canvas, "M2 2 H14 V14 H2 Z", brush, 1.25).RenderTransform = mosaicScale;
                    break;
                case "text":
                    AddStroke(canvas, "M3.0 3.5 H13.0 M8 3.5 V13.2", brush, 1.8);
                    break;
                case "eraser":
                    AddStroke(canvas, "M3.0 10.0 L8.0 4.3 C8.5 3.7 9.4 3.6 10.0 4.2 L12.1 6.1 C12.7 6.6 12.8 7.5 12.2 8.1 L7.0 14.0 H3.6 Z M7.0 14.0 H13.2", brush, 1.45);
                    break;
                case "undo":
                    AddStroke(canvas, "M5.7 4.2 L2.7 7.2 L5.7 10.2 M3.0 7.2 H9.6 C12.1 7.2 13.8 8.8 13.8 11.0 C13.8 12.8 12.4 14.0 10.4 14.0", brush, 1.6);
                    break;
                case "redo":
                    AddStroke(canvas, "M10.3 4.2 L13.3 7.2 L10.3 10.2 M13.0 7.2 H6.4 C3.9 7.2 2.2 8.8 2.2 11.0 C2.2 12.8 3.6 14.0 5.6 14.0", brush, 1.6);
                    break;
                case "close":
                    AddStroke(canvas, "M4 4 L12 12 M12 4 L4 12", brush, 1.7);
                    break;
                case "record-start":
                    AddFill(canvas, "M3.6 3.15 Q3.6 1.35 5.16 2.25 L13.6 7.1 Q15.16 8 13.6 8.9 L5.16 13.75 Q3.6 14.65 3.6 12.85 Z", brush);
                    break;
                case "pin":
                    // Snipaste's embedded 16x16 SVG pin silhouette (four filled subpaths).
                    // The pin fills the whole 16-unit viewbox; scale to 78% so it matches our other ~12-unit icons.
                    ScaleTransform pinScale = new ScaleTransform(0.78, 0.78, 8, 8);
                    AddFill(canvas, "M9.3444993 1.3429301L10.762575-.07514536 16 5.1622799l-1.418075 1.4180754z", brush).RenderTransform = pinScale;
                    AddFill(canvas, "M1.2915186 5.8052367L2.709594 4.3871612l8.827519 8.8275198-1.418075 1.418075z", brush).RenderTransform = pinScale;
                    AddFill(canvas, "M14.038365 4.6155544l-1.367069-1.3637269-1.363727-1.3670694-7.5372652 5.0304142 2.6438921 2.5937551 2.593755 2.6438916z", brush).RenderTransform = pinScale;
                    AddFill(canvas, "M0 16l4.15803-5.337921 1.0395076-1.2667955 1.3303022 1.3303025-1.2534255 1.052877z", brush).RenderTransform = pinScale;
                    break;
                case "save":
                    AddStroke(canvas, "M2.8 2.8 H10.8 L13.2 5.2 V13.2 H2.8 Z M5.2 2.8 V6.5 H10.2 V2.8 M5.2 8.6 H10.8 V12.6 H5.2 Z", brush, 1.35);
                    break;
                case "copy":
                    AddStroke(canvas, "M5.8 4.0 H12.8 V11.0 H5.8 Z M3.2 6.2 V13.2 H10.2", brush, 1.45);
                    break;
                case "chevron":
                    AddStroke(canvas, "M4 6 L8 10 L12 6", brush, 1.5);
                    break;
                case "underline":
                    AddStroke(canvas, "M2.5 13.2 H13.5", brush, 1.0);
                    break;
                default:
                    AddStroke(canvas, "M3 3 H13 V13 H3 Z", brush, 1.3);
                    break;
            }
            Viewbox vb = new Viewbox();
            vb.Width = size;
            vb.Height = size;
            vb.Stretch = Stretch.Uniform;
            vb.Child = canvas;
            vb.HorizontalAlignment = HorizontalAlignment.Center;
            vb.VerticalAlignment = VerticalAlignment.Center;
            vb.IsHitTestVisible = false;
            return vb;
        }

        private static void AddAlphaMask(Canvas c, string base64, Brush brush, double scale = 1.0)
        {
            byte[] bytes = Convert.FromBase64String(base64);
            using (System.IO.MemoryStream stream = new System.IO.MemoryStream(bytes))
            {
                BitmapImage bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                Rectangle rect = new Rectangle();
                rect.Width = 16;
                rect.Height = 16;
                rect.Fill = brush;
                ImageBrush mask = new ImageBrush(bitmap);
                mask.Stretch = Stretch.Fill;
                rect.OpacityMask = mask;
                if (Math.Abs(scale - 1.0) > 0.0001) rect.RenderTransform = new ScaleTransform(scale, scale, 8, 8);
                c.Children.Add(rect);
            }
        }

        private static Path AddStroke(Canvas c, string data, Brush brush, double thickness)
        {
            Path p = new Path();
            p.Data = Geometry.Parse(data);
            p.Stroke = brush;
            p.StrokeThickness = thickness;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.Fill = null;
            c.Children.Add(p);
            return p;
        }

        private static Path AddFill(Canvas c, string data, Brush brush)
        {
            Path p = new Path();
            p.Data = Geometry.Parse(data);
            p.Fill = brush;
            p.Stroke = null;
            c.Children.Add(p);
            return p;
        }
    }
}
