using RailwayErp.MvvmDemo.ViewModels;

namespace RailwayErp.MvvmDemo.Views;

public partial class InspectionsPage : ContentPage
{
    private readonly InspectionsViewModel _vm;

    public InspectionsPage(InspectionsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _vm = viewModel;
    }

    // сенсор запускається, коли сторінка видима, і зупиняється при переході (економія батареї)
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _vm.LoadCommand.Execute(null);
        _vm.StartSensors();
    }

    protected override void OnDisappearing()
    {
        _vm.StopSensors();
        base.OnDisappearing();
    }
}
