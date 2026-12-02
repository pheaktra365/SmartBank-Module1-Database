using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartBank.Application.Interfaces;
using SmartBank.Infrastructure.Persistence;
using SmartBank.Infrastructure.Services;

namespace SmartBank.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SmartBank")
            ?? throw new InvalidOperationException("Connection string 'SmartBank' is missing.");

        services.AddDbContext<SmartBankDbContext>(options =>
            options.UseOracle(connectionString, o => o.CommandTimeout(30)));

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.Section));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IBankingProcedures, BankingProcedures>();
        services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IOtpSender, LoggingOtpSender>();
        services.AddSingleton<IStatementExporter, StatementExporter>();
        services.AddSingleton<IClock, SystemClock>();
        return services;
    }
}
