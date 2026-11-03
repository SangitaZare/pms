using FluentValidation;
using Microsoft.AspNetCore.Mvc.Filters;
using Pms.Application.Common;

namespace Pms.Api.Filters;

/// <summary>Runs the FluentValidation validator for each action argument and reports field-level errors the Angular forms can show.</summary>
public class ValidationFilter(IServiceProvider services) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var errors = new Dictionary<string, List<string>>();

        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null)
                continue;

            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (services.GetService(validatorType) is not IValidator validator)
                continue;

            var result = await validator.ValidateAsync(new ValidationContext<object>(argument), context.HttpContext.RequestAborted);
            foreach (var failure in result.Errors)
            {
                if (!errors.TryGetValue(failure.PropertyName, out var list))
                    errors[failure.PropertyName] = list = [];
                list.Add(failure.ErrorMessage);
            }
        }

        if (errors.Count > 0)
            throw new ValidationAppException(errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));

        await next();
    }
}
