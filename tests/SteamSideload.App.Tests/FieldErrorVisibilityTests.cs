using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Models;
using Xunit;

namespace SteamSideload.App.Tests;

/// <summary>
/// 空表单刚打开时不应该满屏红字：错误只在"用户碰过这个字段"后才显示，
/// 但按钮可用性始终按完整校验结果计算。
/// </summary>
public class FieldErrorVisibilityTests
{
    [Fact]
    public void LoadSettings_HidesErrorsForUntouchedFields()
    {
        var vm = CustomManifestViewModelTests.NewVm();
        vm.LoadSettings(new AppSettings());

        Assert.NotEmpty(vm.FieldErrors);
        Assert.Empty(vm.VisibleFieldErrors);
    }

    [Fact]
    public void EditingField_RevealsThatFieldsErrorOnly()
    {
        var vm = CustomManifestViewModelTests.NewVm();
        vm.LoadSettings(new AppSettings());

        vm.AppId = "abc";

        Assert.True(vm.VisibleFieldErrors.ContainsKey(nameof(vm.AppId)));
        Assert.False(vm.VisibleFieldErrors.ContainsKey(nameof(vm.DepotId)));
    }

    [Fact]
    public void ClearingEditedField_StillShowsRequiredError()
    {
        var vm = CustomManifestViewModelTests.NewVm();
        vm.LoadSettings(new AppSettings());

        vm.DisplayName = "abc";
        vm.DisplayName = "";

        Assert.True(vm.VisibleFieldErrors.ContainsKey(nameof(vm.DisplayName)));
    }
}
