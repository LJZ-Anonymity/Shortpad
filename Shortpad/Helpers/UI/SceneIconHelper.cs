using System.Windows.Media.Imaging;
using Shortpad.Contracts.Models;
using Shortpad.UI.Media;
using Shortpad.UI.UserControls;
using System.Windows.Controls;
using System.Windows.Media;
using Shortpad.Managers;
using Shortpad.Models;
using System.Windows;

namespace Shortpad.Helpers.UI
{
    /// <summary>解析场景图标路径并创建菜单/面板使用的图像控件。</summary>
    internal static class SceneIconHelper
    {
        public static readonly IReadOnlyList<string> DefaultSceneTypes = new[] { "_global", "common", "taskbar", "desktop" };
        private const string DefaultImagePath = "pack://application:,,,/Resources/Images/States/app_enabled.png";
        private const string ResourcePrefix = "/Resources/Images/";
        private const string PackPrefix = "pack://application:,,,";

        public static bool IsDefaultScene(string key) => !string.IsNullOrEmpty(key) && DefaultSceneTypes.Contains(key);

        public static FrameworkElement CreateSceneImage(SceneData sceneData, bool isMenu, bool showErrorToast = true)
        {
            ImageSource source;
            try
            {
                source = ResolveSceneImageSource(sceneData);
            }
            catch (Exception ex)
            {
                if (showErrorToast)
                    new ToastManager().Show("加载场景图片失败：" + ex.Message, ToastType.Error);
                source = LoadDefaultImage();
            }
            return CreateImageControl(sceneData, source, isMenu);
        }

        public static ImageSource ResolveSceneImageSource(SceneData sceneData)
        {
            if (string.IsNullOrEmpty(sceneData.SceneIconPath))
                return LoadDefaultImage();

            // 旧配置可能仍保存 PNG 路径，先查兼容映射，迁移后统一使用矢量图标。
            if (LegacyIconMap.TryResolve(sceneData.SceneIconPath, out var legacyIcon))
                return legacyIcon!;

            try
            {
                string uriString = sceneData.SceneIconPath.StartsWith(ResourcePrefix)
                    ? PackPrefix + sceneData.SceneIconPath
                    : sceneData.SceneIconPath;

                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(uriString, UriKind.RelativeOrAbsolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch
            {
                return LoadDefaultImage();
            }
        }

        private static ImageSource LoadDefaultImage()
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(DefaultImagePath, UriKind.Absolute);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }

        private static FrameworkElement CreateImageControl(SceneData sceneData, ImageSource source, bool isMenu)
        {
            int size = isMenu ? 16 : 24;
            if (IsDefaultScene(sceneData.SceneName) || Shortpad.UI.Converters.IsLucideIconConverter.IsBuiltIn(source))
            {
                // 默认场景使用单色蒙版，跟随主题图标颜色；自定义场景保留原图颜色。
                var icon = new IconImage
                {
                    Margin = new Thickness(5, 0, 0, 0),
                    Source = source,
                    Width = size,
                    Height = size
                };
                icon.SetResourceReference(IconImage.ColorProperty, "ImageBrush");
                return icon;
            }
            return new Image
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 0, 0),
                Source = source,
                Width = size,
                Height = size
            };
        }
    }
}
