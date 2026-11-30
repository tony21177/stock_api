using FluentValidation;
using stock_api.Common.Constant;
using stock_api.Controllers.Request;

namespace stock_api.Controllers.Validator
{
    public class UpdateQcValidator : AbstractValidator<UpdateQcRequest>
    {
        public UpdateQcValidator()
        {
            RuleFor(request => request.MainId).NotEmpty().WithMessage("mainId為必須");

            RuleFor(request => request.NewLotNumberTestResult)
                .Must(result => CommonConstants.NewLotNumberTestResult.GetAllValues().Contains(result!)).When(request => !string.IsNullOrEmpty(request.NewLotNumberTestResult))
                    .WithMessage($"newLotNumberTestResult必須為{string.Join(",", CommonConstants.NewLotNumberTestResult.GetAllValues())}");
            RuleFor(request => request.PreTestResult)
                .Must(result => CommonConstants.PreTestResult.GetAllValues().Contains(result!)).When(request => !string.IsNullOrEmpty(request.PreTestResult))
                    .WithMessage($"preTestResult必須為{string.Join(",", CommonConstants.PreTestResult.GetAllValues())}");

            RuleFor(request => request.Details)
                .Must(details => details!.Select(d => d.ItemNumber).Distinct().Count() == details!.Count).When(request => request.Details != null)
                    .WithMessage("details的itemNumber不可重複");
            RuleFor(request => request.AcceptanceDetails)
                .Must(details => details!.Select(d => d.ItemNumber).Distinct().Count() == details!.Count).When(request => request.AcceptanceDetails != null)
                    .WithMessage("acceptanceDetails的itemNumber不可重複");
        }
    }
}
