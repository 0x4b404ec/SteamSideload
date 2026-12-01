using CommunityToolkit.Mvvm.ComponentModel;

using SteamSideload.Core.Models;

namespace SteamSideload.App.ViewModels;

/// <summary>
/// 下拉框里的一条预设。持有真实的 <see cref="CustomManifestPreset"/>，
/// 界面只读 <see cref="Name"/>，改名字必须走 <see cref="Rename"/> 以便刷新绑定。
/// </summary>
public sealed class PresetItemViewModel : ObservableObject
{
    public PresetItemViewModel(CustomManifestPreset model) => Model = model;

    public CustomManifestPreset Model { get; }

    public string Name => Model.Name;

    public void Rename(string name)
    {
        Model.Name = name;
        OnPropertyChanged(nameof(Name));
    }
}
