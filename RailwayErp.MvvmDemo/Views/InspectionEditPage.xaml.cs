using RailwayErp.MvvmDemo.ViewModels;

namespace RailwayErp.MvvmDemo.Views;

public partial class InspectionEditPage : ContentPage
{
    public InspectionEditPage(InspectionEditViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
