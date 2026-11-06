using Jornal.Core.Comum;
using Jornal.Infrastructure;
using Jornal.Infrastructure.Ciclo;
using Jornal.Web.Services;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews(opcoes =>
    opcoes.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

builder.Services.AddOptions<JornalOptions>()
    .Bind(builder.Configuration.GetSection(JornalOptions.Secao))
    .ValidateOnStart();

builder.Services.AddJornalInfrastructure(builder.Configuration);
builder.Services.AddDataProtection();
builder.Services.AddSingleton<ProtetorDeEstado>();
builder.Services.AddScoped<PerfilDoNavegador>();

if (builder.Configuration.GetValue("Jornal:Agendador:Ativo", true))
    builder.Services.AddHostedService<AgendadorEdicaoService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Erro");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Home/NaoEncontrado");
app.UseHttpsRedirection();
app.UseRouting();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
