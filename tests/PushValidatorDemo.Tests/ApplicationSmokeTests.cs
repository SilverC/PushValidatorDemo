using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using PushValidatorDemo.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace PushValidatorDemo.Tests
{
    public sealed class ApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string databasePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((context, configuration) =>
            {
                // Use only test configuration, never appsettings or optional secrets.json.
                configuration.Sources.Clear();
                configuration.AddInMemoryCollection(new Dictionary<string, string>
                {
                    ["ConnectionStrings:DefaultConnection"] = "Data Source=" + databasePath
                });
            });
        }

        protected override TestServer CreateServer(IWebHostBuilder builder)
        {
            var server = base.CreateServer(builder);
            using (var scope = server.Host.Services.CreateScope())
            {
                scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureCreated();
            }
            return server;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && File.Exists(databasePath))
            {
                File.Delete(databasePath);
            }
        }
    }

    public class ApplicationSmokeTests : IClassFixture<ApplicationFactory>
    {
        private readonly ApplicationFactory factory;

        public ApplicationSmokeTests(ApplicationFactory factory)
        {
            this.factory = factory;
        }

        private HttpClient CreateClient()
        {
            return factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://localhost")
            });
        }

        private static string AntiforgeryToken(string html)
        {
            var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
            Assert.True(match.Success, "The form must include an antiforgery token.");
            return WebUtility.HtmlDecode(match.Groups[1].Value);
        }

        [Fact]
        public async Task LoginPageRendersRazorForm()
        {
            using (var client = CreateClient())
            {
                var response = await client.GetAsync("/Account/Login");
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal("text/html", response.Content.Headers.ContentType.MediaType);
                AntiforgeryToken(await response.Content.ReadAsStringAsync());
            }
        }

        [Fact]
        public async Task AnonymousHomeRequestRequiresLogin()
        {
            using (var client = CreateClient())
            {
                var response = await client.GetAsync("/");
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                Assert.Contains("/Account/Login", response.Headers.Location.ToString());
            }
        }

        [Fact]
        public async Task LoginPostRejectsMissingAntiforgeryToken()
        {
            using (var client = CreateClient())
            {
                var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["Email"] = "nobody@example.invalid",
                        ["Password"] = "Invalid-Password9!"
                    }));
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            }
        }

        [Fact]
        public async Task InvalidPasswordDoesNotAuthenticate()
        {
            using (var client = CreateClient())
            {
                var form = await client.GetStringAsync("/Account/Login");
                var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["Email"] = "nobody@example.invalid",
                        ["Password"] = "Invalid-Password9!",
                        ["__RequestVerificationToken"] = AntiforgeryToken(form)
                    }));
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Contains("Invalid login attempt.", await response.Content.ReadAsStringAsync());
                Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/")).StatusCode);
            }
        }

        [Fact]
        public async Task RegistrationLogoutAndPasswordLoginUseLocalIdentityStore()
        {
            using (var client = CreateClient())
            {
                var email = Guid.NewGuid() + "@example.invalid";
                const string password = "Local-Test-Password9!";
                var registration = await client.GetStringAsync("/Account/Register");
                var registered = await client.PostAsync("/Account/Register", new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["Email"] = email,
                        ["Password"] = password,
                        ["ConfirmPassword"] = password,
                        ["__RequestVerificationToken"] = AntiforgeryToken(registration)
                    }));
                Assert.Equal(HttpStatusCode.Redirect, registered.StatusCode);

                var home = await client.GetAsync("/");
                Assert.Equal(HttpStatusCode.OK, home.StatusCode);
                var loggedOut = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = AntiforgeryToken(await home.Content.ReadAsStringAsync())
                    }));
                Assert.Equal(HttpStatusCode.Redirect, loggedOut.StatusCode);
                Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/")).StatusCode);

                var login = await client.GetStringAsync("/Account/Login");
                var loggedIn = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["Email"] = email,
                        ["Password"] = password,
                        ["RememberMe"] = "false",
                        ["__RequestVerificationToken"] = AntiforgeryToken(login)
                    }));
                Assert.Equal(HttpStatusCode.Redirect, loggedIn.StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/")).StatusCode);
            }
        }
    }
}
