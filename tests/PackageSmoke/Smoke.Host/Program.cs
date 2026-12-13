using EByte.Splicer.Smoke.Host;

return args.Length == 1 ? SmokeTest.Run(args[0]) : SmokeTest.Usage();
