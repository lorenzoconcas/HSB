---
title: Quick start
section: Start here
order: 10
---

# Quick start

```csharp
using HSB;

var config = new Configuration { Port = 8080 };
config.Get("/", (Request req, Response res) => res.Send("Hello from HSB"));
new Server(config).Start();
```
