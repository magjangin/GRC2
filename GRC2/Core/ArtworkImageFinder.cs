using System;
using UnityEngine;

namespace GRC2.Core
{
    /// <summary>
    /// 플레이 씬에서 이름이 "ArtWork"인 UI Image를 찾는 도우미입니다. 게임 타입이 소유하지 않는 오브젝트라 이름으로 찾습니다.
    /// </summary>
    internal static class ArtworkImageFinder
    {
        public const string DefaultArtworkObjectName = "ArtWork";

        public static bool IsCachedImageValid(UnityEngine.UI.Image image, int sceneHash)
        {
            return image != null &&
                image.gameObject != null &&
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetHashCode() == sceneHash;
        }

        public static UnityEngine.UI.Image FindArtworkImage(string objectName = DefaultArtworkObjectName)
        {
            if (string.IsNullOrEmpty(objectName))
                return null;

            var image = FindImageByGameObjectName(objectName);
            if (image != null)
                return image;

            image = FindImageUnderSceneRoots(objectName);
            if (image != null)
                return image;

            return FindImageByScanningImages(objectName);
        }

        private static UnityEngine.UI.Image FindImageByGameObjectName(string objectName)
        {
            GameObject artWorkObj = GameObject.Find(objectName);
            return artWorkObj != null ? artWorkObj.GetComponent<UnityEngine.UI.Image>() : null;
        }

        private static UnityEngine.UI.Image FindImageUnderSceneRoots(string objectName)
        {
            var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
                return null;

            var rootObjects = activeScene.GetRootGameObjects();
            if (rootObjects == null)
                return null;
            foreach (var root in rootObjects)
            {
                if (root == null)
                    continue;
                Transform found = root.transform.Find(objectName);
                if (found == null)
                    continue;

                var image = found.GetComponent<UnityEngine.UI.Image>();
                if (image != null)
                    return image;
            }

            return null;
        }

        private static UnityEngine.UI.Image FindImageByScanningImages(string objectName)
        {
            UnityEngine.UI.Image[] images = UnityEngine.Object.FindObjectsOfType<UnityEngine.UI.Image>();
            if (images == null)
                return null;

            foreach (var image in images)
            {
                if (image != null &&
                    image.gameObject != null &&
                    string.Equals(image.gameObject.name, objectName, StringComparison.OrdinalIgnoreCase))
                {
                    return image;
                }
            }

            return null;
        }
    }
}
