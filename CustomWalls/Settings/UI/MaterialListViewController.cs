using AssetBundleLoadingTools.Utilities;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.ViewControllers;
using CustomWalls.Data;
using CustomWalls.Utilities;
using HMUI;
using System;
using System.Linq;
using UnityEngine;
using Zenject;

namespace CustomWalls.Settings.UI;

internal class MaterialListViewController : BSMLResourceViewController
{
    [Inject] private readonly MaterialAssetLoader materialAssetLoader = null!;
    
    public override string ResourceName => "CustomWalls.Settings.UI.Views.materialList.bsml";

    private bool isReloading = false;
    private GameObject preview;
    private ColorSchemesSettings currentColorScheme = null;

    // Objects
    private GameObject materialObject;

    public Action<CustomMaterial> customMaterialChanged;

    [UIComponent("materialList")]
    public CustomListTableData customListTableData = null;


    [UIAction("materialSelect")]
    public async void Select(TableView _, int row)
    {
        try
        {
            ClearObjects();

            var material = await materialAssetLoader.Select(row);

            if (row == materialAssetLoader.SelectedMaterialIdx && preview)
            {
                GenerateMaterialPreview(material);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex);
        }
    }

    [UIAction("reloadMaterials")]
    public async void ReloadMaterials()
    {
        if (isReloading) return;

        try
        {
            isReloading = true;
            ClearObjects();
            await materialAssetLoader.Reload();
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex);
        }
        finally
        {
            isReloading = false;
        }
    }

    [UIAction("#post-parse")]
    public void SetupList()
    {
        customListTableData.Data.Clear();
        foreach (WallInfo wall in materialAssetLoader.Walls)
        {
            Sprite sprite = wall.Icon
                ? Sprite.Create(wall.Icon, new Rect(0, 0, wall.Icon.width, wall.Icon.height), new Vector2(0.5f, 0.5f))
                : null;
            customListTableData.Data.Add(new CustomListTableData.CustomCellInfo(wall.Name, wall.Author, sprite));
        }

        customListTableData.TableView.ReloadData();

        customListTableData.TableView.ScrollToCellWithIdx(materialAssetLoader.SelectedMaterialIdx, TableView.ScrollPositionType.Beginning, false);
        customListTableData.TableView.SelectCellWithIdx(materialAssetLoader.SelectedMaterialIdx);
    }

    protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
    {
        base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
        currentColorScheme = Resources.FindObjectsOfTypeAll<GameplaySetupViewController>().LastOrDefault().colorSchemesSettings;

        if (!preview)
        {
            preview = new();
            preview.transform.position = new Vector3(3.30f, 1.25f, 1.70f);
            preview.transform.Rotate(0.0f, -22.5f, 0.0f);
        }

        materialAssetLoader.WallsLoaded += WallsLoaded;

        if (materialAssetLoader.IsLoaded) WallsLoaded();
    }

    private void WallsLoaded()
    {
        SetupList();
        Select(customListTableData.TableView, materialAssetLoader.SelectedMaterialIdx);
    }

    protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling)
    {
        base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        materialAssetLoader.WallsLoaded -= WallsLoaded;
        ClearPreview();
    }

    private void GenerateMaterialPreview(CustomMaterial material)
    {
        ClearObjects();

        if (material.NeedsOpaqueTexture)
        {
            ShaderRepair.EnsureOpaqueTexture();
        }

        customMaterialChanged?.Invoke(material);
        InitializePreviewObjects(material, preview.transform);
    }

    private void InitializePreviewObjects(CustomMaterial customMaterial, Transform transform)
    {
        if (!customMaterial.GameObject)
        {
            return;
        }

        materialObject = CreatePreviewMaterial(customMaterial.GameObject, transform);
        if (!materialObject)
        {
            return;
        }

        // Fix irregular model scales (in most cases)
        foreach (Transform child in materialObject.GetComponentsInChildren<Transform>(false))
        {
            if (child)
            {
                child.localScale = Vector3.one;
                child.localPosition = Vector3.zero;
            }
        }

        if (customMaterial.Descriptor.ReplaceMesh)
        {
            // Account for custom mesh scale being weird in previews
            materialObject.transform.localScale = new Vector3(0.375f, 1.25f, 2.5f);
        }
        else
        {
            var meshFilter = materialObject.GetComponentInChildren<MeshFilter>();
            if (meshFilter)
            {
                meshFilter.sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                materialObject.transform.localScale = new Vector3(0.3f, 1f, 2f);
            }
            else
            {
                materialObject.transform.localScale = new Vector3(15f, 50.0f, 100f);
            }
        }

        Renderer renderer = materialObject.gameObject?.GetComponentInChildren<Renderer>();
        MaterialUtils.SetColors(renderer?.materials, currentColorScheme.GetSelectedColorScheme().obstaclesColor);
    }

    private GameObject CreatePreviewMaterial(GameObject material, Transform transform)
    {
        GameObject gameObject = InstantiateGameObject(material, transform);
        return gameObject;
    }

    private GameObject InstantiateGameObject(GameObject gameObject, Transform transform = null)
    {
        if (gameObject)
        {
            return transform ? Instantiate(gameObject, transform) : Instantiate(gameObject);
        }

        return null;
    }

    private void ClearPreview()
    {
        ClearObjects();
        DestroyGameObject(ref preview);
    }

    private void ClearObjects()
    {
        DestroyGameObject(ref materialObject);
    }

    private void DestroyGameObject(ref GameObject gameObject)
    {
        if (gameObject)
        {
            Destroy(gameObject);
            gameObject = null;
        }
    }
}