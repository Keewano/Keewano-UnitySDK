# Keewano Unity SDK

This is the official Keewano SDK for Unity. It enables seamless integration of KeewanoDB into your
Unity games. You can use the SDK while storing data in KeewanoDB: its compact data format and
background processing let your application run smoothly under big data loads and with minimal
hardware requirements. KeewanoDB stores the data in an AI-native format and provides your
applications and agents with an agentic database, temporal memory and dynamic capabilities in one
place.

Learn more about querying data with [MCP](https://docs.keewano.com/analytics/mcp-for-agents),
[SQL](https://docs.keewano.com/sql-query-studio/guide) and
[LUA](https://docs.keewano.com/lua-scripting/guide).

## Getting started

1. Download the `.unitypackage` from the [releases page](https://github.com/Keewano/Keewano-UnitySDK/releases)
   and import it into your Unity project.
2. Open **Edit > Project Settings > Keewano** and enter your project's API key (you can find it
   in the [Keewano app](https://app.keewano.com)).
3. Identify your users and report the events that matter to your game:

```csharp
KeewanoSDK.SetUserId(USER_ID);

KeewanoSDK.ReportInAppPurchase("gems_100", 499u); // after server-side receipt validation
KeewanoSDK.ReportOnboardingMilestone("finished_tutorial_step_1");
```

Game launches, sessions, scene transitions, Unity UI button clicks, connectivity changes and
unhandled exceptions are tracked automatically. Add the
`KeewanoWindow` component to your window prefabs to track windows and popups.

## Install with AI

If you use [Claude Code](https://claude.com/claude-code), the optional
**[`keewano-unity-sdk` skill](skill/keewano-unity-sdk/)** turns Claude into an integration partner for
this SDK: it surveys your project for instrumentation gaps, proposes concrete event reports at specific
file/line locations, and flags anti-patterns.

To install, copy the `skill/keewano-unity-sdk/` folder into Claude Code's skills directory -
`<your-project>/.claude/skills/` (project-scoped) or `~/.claude/skills/` (user-scoped) - and restart
Claude Code. Re-copy it when you upgrade the SDK. Details are in the
[skill's README](skill/keewano-unity-sdk/README.md).

## Documentation

For comprehensive guides, API references and further details on integrating the Keewano SDK into
your projects, visit our [Documentation Site](https://docs.keewano.com/sdks/unitysdk).

## License

[Apache License 2.0](https://github.com/Keewano/Keewano-UnitySDK/blob/main/LICENSE.md).
