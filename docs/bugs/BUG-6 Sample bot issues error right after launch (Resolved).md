# BUG-6 Sample bot issues error right after launch (Resolved)

Sometimes it is necessary to launch the sample bot twice, because at the first launch it issues an error right after the launch.

**Steps to reproduce**

1. Run the Emulator.
1. Run the sample bot and aim it at the Emulator.

**Expected.** The bot runs correctly. Message is shown: "@<bot> is running... Press Escape to terminate" ("<bot>" is the name of the bot).

**Actual.** The bot issues an error (see relevant Bot log). One should launch it again to get rid of the error. The behaviour is not stable. Sometimes the bot runs correctly on the first launch.

**Relevant Emulator log**

```
      Request starting HTTP/1.1 POST http://localhost:5134/bot1234567890:abcdefghijklmnopqrstuvwxyz123456789/getMe - - 0
warn: Microsoft.AspNetCore.HttpsPolicy.HttpsRedirectionMiddleware[3]
      Failed to determine the https port for redirect.
info: System.Net.Http.HttpClient.Default.LogicalHandler[100]
      Start processing HTTP request POST https://api.telegram.org/bot1234567890:abcdefghijklmnopqrstuvwxyz123456789/getMe
info: System.Net.Http.HttpClient.Default.ClientHandler[100]
      Sending HTTP request POST https://api.telegram.org/bot1234567890:abcdefghijklmnopqrstuvwxyz123456789/getMe
fail: Microsoft.AspNetCore.Diagnostics.DeveloperExceptionPageMiddleware[1]
      An unhandled exception has occurred while executing the request.
      System.Threading.Tasks.TaskCanceledException: A task was canceled.
       ---> System.Threading.Tasks.TaskCanceledException: A task was canceled.
         at Microsoft.Extensions.Http.Logging.LoggingHttpMessageHandler.<SendCoreAsync>g__Core|4_0(HttpRequestMessage request, Boolean useAsync, CancellationToken cancellationToken)
         at Microsoft.Extensions.Http.Logging.LoggingScopeHttpMessageHandler.<SendCoreAsync>g__Core|4_0(HttpRequestMessage request, Boolean useAsync, CancellationToken cancellationToken)
         at System.Net.Http.HttpClient.<SendAsync>g__Core|83_0(HttpRequestMessage request, HttpCompletionOption completionOption, CancellationTokenSource cts, Boolean disposeCts, CancellationTokenSource pendingRequestsCts, CancellationToken originalCancellationToken)
         --- End of inner exception stack trace ---
         at System.Net.Http.HttpClient.HandleFailure(Exception e, Boolean telemetryStarted, HttpResponseMessage response, CancellationTokenSource cts, CancellationToken cancellationToken, CancellationTokenSource pendingRequestsCts)
         at System.Net.Http.HttpClient.<SendAsync>g__Core|83_0(HttpRequestMessage request, HttpCompletionOption completionOption, CancellationTokenSource cts, Boolean disposeCts, CancellationTokenSource pendingRequestsCts, CancellationToken originalCancellationToken)
         at TgBotApiEmulator.Middleware.RecordingProxyMiddleware.InvokeAsync(HttpContext context, RequestDelegate next) in C:\Users\Egor\projects\TgBotApiEmulator\src\TgBotApiEmulator\Middleware\RecordingProxyMiddleware.cs:line 66
         at Microsoft.AspNetCore.Builder.UseMiddlewareExtensions.InterfaceMiddlewareBinder.<>c__DisplayClass2_0.<<CreateMiddleware>b__0>d.MoveNext()
      --- End of stack trace from previous location ---
         at Swashbuckle.AspNetCore.SwaggerUI.SwaggerUIMiddleware.Invoke(HttpContext httpContext)
         at Swashbuckle.AspNetCore.Swagger.SwaggerMiddleware.Invoke(HttpContext httpContext, ISwaggerProvider swaggerProvider)
         at Microsoft.AspNetCore.Authorization.AuthorizationMiddleware.Invoke(HttpContext context)
         at Microsoft.AspNetCore.Authentication.AuthenticationMiddleware.Invoke(HttpContext context)
         at Microsoft.AspNetCore.Diagnostics.DeveloperExceptionPageMiddlewareImpl.Invoke(HttpContext context)
info: Microsoft.AspNetCore.Hosting.Diagnostics[2]
      Request finished HTTP/1.1 POST http://localhost:5134/bot1234567890:abcdefghijklmnopqrstuvwxyz123456789/getMe - 500 - text/plain;+charset=utf-8 950.5890ms
```

**Relevant bot log**

```
dotnet run --project ./src/TgBotSample/TgBotSample.csproj -- http://localhost:5134
Unhandled exception. Telegram.Bot.Exceptions.RequestException: There was an exception during deserialization of the response
 ---> System.Text.Json.JsonException: 'S' is an invalid start of a value. Path: $ | LineNumber: 0 | BytePositionInLine: 0.
 ---> System.Text.Json.JsonReaderException: 'S' is an invalid start of a value. LineNumber: 0 | BytePositionInLine: 0.
   at System.Text.Json.ThrowHelper.ThrowJsonReaderException(Utf8JsonReader& json, ExceptionResource resource, Byte nextByte, ReadOnlySpan`1 bytes)
   at System.Text.Json.Utf8JsonReader.ConsumeValue(Byte marker)
   at System.Text.Json.Utf8JsonReader.ReadFirstToken(Byte first)
   at System.Text.Json.Utf8JsonReader.ReadSingleSegment()
   at System.Text.Json.Utf8JsonReader.Read()
   at System.Text.Json.Serialization.JsonConverter`1.ReadCore(Utf8JsonReader& reader, T& value, JsonSerializerOptions options, ReadStack& state)
   --- End of inner exception stack trace ---
   at System.Text.Json.ThrowHelper.ReThrowWithPath(ReadStack& state, JsonReaderException ex)
   at System.Text.Json.Serialization.JsonConverter`1.ReadCore(Utf8JsonReader& reader, T& value, JsonSerializerOptions options, ReadStack& state)
   at System.Text.Json.Serialization.Metadata.JsonTypeInfo`1.ContinueDeserialize[TReadBufferState,TStream](TReadBufferState& bufferState, JsonReaderState& jsonReaderState, ReadStack& readStack, T& value)
   at System.Text.Json.Serialization.Metadata.JsonTypeInfo`1.DeserializeAsync[TReadBufferState,TStream](TStream utf8Json, TReadBufferState bufferState, CancellationToken cancellationToken)
   at System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsyncCore[T](HttpContent content, JsonSerializerOptions options, CancellationToken cancellationToken)
   at Telegram.Bot.TelegramBotClient.DeserializeContent[T](HttpResponseMessage httpResponse, Func`2 validate, CancellationToken cancellationToken)
   --- End of inner exception stack trace ---
   at Telegram.Bot.TelegramBotClient.DeserializeContent[T](HttpResponseMessage httpResponse, Func`2 validate, CancellationToken cancellationToken)
   at Telegram.Bot.TelegramBotClient.SendRequest[TResponse](IRequest`1 request, CancellationToken cancellationToken)
   at Telegram.Bot.TelegramBotClientExtensions.GetMe(ITelegramBotClient botClient, CancellationToken cancellationToken)
   at Program.<Main>$(String[] args) in C:\Users\Egor\projects\TgBotApiEmulator\src\TgBotSample\Program.cs:line 27
   at Program.<Main>(String[] args)
```

## Preliminary analysis

## Solution draft

## Affected use cases

* UST-T ...
    * USC-C.1 ...
    * USC-C.2 ...
