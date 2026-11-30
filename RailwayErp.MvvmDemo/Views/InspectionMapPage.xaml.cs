using RailwayErp.MvvmDemo.ViewModels;

namespace RailwayErp.MvvmDemo.Views;

public partial class InspectionMapPage : ContentPage
{
    public InspectionMapPage(InspectionMapViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        (BindingContext as InspectionMapViewModel)?.LoadCommand.Execute(null);
    }
}
