#Requires -Version 7.6
# 仅监听本机回环地址，使用内存中的模拟回复。无需游戏、用户配置或 API 密钥。
$ErrorActionPreference = 'Stop'
$lib = Join-Path $PSScriptRoot '../src/Workshop.Infrastructure/bin/Release/net10.0'
Add-Type -Path "$lib/Workshop.Core.dll"
Add-Type -Path "$lib/Workshop.Infrastructure.dll"

function Check($valid, $message) {
    if (!$valid) { throw $message }
}
function Reject([scriptblock]$action, $message, [type]$expected = [IO.InvalidDataException]) {
    try { $null = & $action }
    catch {
        for ($ex = $_.Exception; $ex; $ex = $ex.InnerException) {
            if ($ex -is $expected) { return }
        }
        throw
    }
    throw $message
}
function Json($value) { ConvertTo-Json -InputObject $value -Depth 20 -Compress }
function Completion($content, $reason = 'stop') {
    Json @{ choices = @(@{ message = @{ content = $content }; finish_reason = $reason }) }
}
function Request($route, $maxTokens = 4096) {
    $context = $server.GetContextAsync().WaitAsync($limit).GetAwaiter().GetResult()
    $request = $context.Request
    Check ($request.HttpMethod -eq 'POST' -and $request.RawUrl -ceq "/v1/$route") '请求方法或路径错误'
    Check (!$request.Headers['Authorization'] -and !$request.Headers['Cookie']) '无密钥模式携带了凭据'
    $reader = [IO.StreamReader]::new($request.InputStream)
    try { $data = $reader.ReadToEnd() | ConvertFrom-Json -AsHashtable }
    finally { $reader.Dispose() }
    if ($route -eq 'chat/completions') {
        Check ($data.Count -eq 4 -and $data.model -ceq 'chat' -and $data.response_format.type -ceq 'json_object' -and
            $data.max_tokens -gt 0 -and $data.max_tokens -le $maxTokens) '文本请求字段或输出限制错误'
        Check ($data.messages.Count -eq 2 -and $data.messages[0].role -ceq 'system' -and
            $data.messages[1].role -ceq 'user' -and $data.messages[0].content -match 'JSON') '缺少格式约束或多发了消息'
    }
    else {
        Check ($data.Count -eq 5 -and $data.model -ceq 'image' -and $data.n -eq 1 -and
            $data.size -ceq '1024x1024' -and $data.response_format -ceq 'b64_json' -and
            $data.prompt.EndsWith('模拟图片')) '图片请求字段或格式错误'
    }
    return $context, $data
}
function Reply($context, [string]$body, [int]$status = 200) {
    $response = $context.Response
    $response.StatusCode = $status
    if ($status -eq 307) { $response.RedirectLocation = "$root/redirect" }
    $bytes = [Text.Encoding]::UTF8.GetBytes($body)
    $response.ContentType = 'application/json'
    $response.ContentLength64 = $bytes.Length
    $response.OutputStream.Write($bytes)
    $response.Close()
}

# 向系统申请空闲回环端口。即使预期失败，请求目标也始终在本机。
$probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
$probe.Start()
$port = $probe.LocalEndpoint.Port
$probe.Stop()
$root = "http://127.0.0.1:$port"
$server = [Net.HttpListener]::new()
$server.Prefixes.Add("$root/")
$limit = [TimeSpan]::FromSeconds(10)
$token = [Threading.CancellationToken]::None
$ai = [Workshop.Infrastructure.AiMaterials]
$cfg = [Workshop.Infrastructure.AiProfile]::new('Compatible', "$root/v1", 'chat', 'image')
$cfg.Validate()
foreach ($url in 'http://example.invalid/v1', 'https://example.invalid/v1?token=demo', 'https://user@example.invalid') {
    Reject { [Workshop.Infrastructure.AiProfile]::new('Compatible', $url, 'chat', '').Validate() } '允许不安全地址'
}
Reject { [Workshop.Infrastructure.AiProfile]::new('OpenAI', "$root/v1", 'chat', '').Validate() } '允许覆盖官方地址'
try {
    $server.Start()
    $task = $ai::GenerateFx($cfg, '', '模拟特效', $token)
    $ctx, $data = Request 'chat/completions'
    Check ($data.messages[1].content -ceq '模拟特效') '额外发送了用户数据'
    $fx = '{"pattern":"burst","r":51,"g":110,"b":209,"duration":600,"count":5}'
    Reply $ctx (Completion $fx)
    $result = $task.WaitAsync($limit).GetAwaiter().GetResult()
    Check ($result.Pattern -ceq 'burst' -and $result.Count -eq 5 -and $result.Duration -eq 600) '特效解析错误'

    $task = $ai::GeneratePixelIcon($cfg, '', '模拟像素', $token)
    $ctx, $data = Request 'chat/completions'
    $pixels = @{ palette = @('#121212','#99BBEE'); rows = @('0000111111110000') * 16 }
    Reply $ctx (Completion (Json $pixels))
    $icon = $task.WaitAsync($limit).GetAwaiter().GetResult()
    $rgba = [Convert]::FromBase64String($icon)
    Check ($rgba.Length -eq 16384 -and $rgba[3] -eq 0 -and $rgba[8320] -eq 153 -and $rgba[8323] -eq 255) '缩放、颜色或裁圆错误'

    $task = $ai::GenerateImage($cfg, '', '模拟图片', $token)
    $ctx, $data = Request 'images/generations'
    $png = 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII='
    Reply $ctx (Json @{ data = @(@{ b64_json = $png }) })
    Check ([Convert]::ToBase64String($task.WaitAsync($limit).GetAwaiter().GetResult()) -ceq $png) '图片数据不一致'

    $draft = [Workshop.Core.Creation]::NewStackSkill().ToJson() | ConvertFrom-Json
    $draft.stack.icon = $icon
    $current = [Workshop.Core.Creation]::FromJson((Json $draft))
    $draft.stack.icon = ''
    $draft.stack.attack = 14
    foreach ($proposed in $null, $draft) {
        $task = $ai::Design($cfg, '', '调整攻击', $current, $token)
        $ctx, $data = Request 'chat/completions'
        $sent = $data.messages[1].content
        Check (!$sent.Contains($icon) -and $sent.Length -lt 10000 -and $sent.Contains('调整攻击')) '对话上传了图标或缺少需求'
        Reply $ctx (Completion (Json @{ message = '已收到。'; draft = $proposed }))
        $answer = $task.WaitAsync($limit).GetAwaiter().GetResult()
        Check ($answer.Message -ceq '已收到。') '对话消息丢失'
        if ($proposed) { Check ($answer.Draft.Stack.Attack -eq 14) '对话草稿丢失' }
        else { Check (!$answer.Draft) '普通问答生成了非预期草稿' }
    }
    $plan = [Workshop.Core.SkillPlan]::FromCreation($current)
    $task = $ai::DesignCards($cfg, '', '把暴击率改为 42%', $plan, $token)
    $ctx, $data = Request 'chat/completions' 8192
    $rules = $data.messages[0].content
    $inputText = $data.messages[1].content
    Check ($rules -ceq [Workshop.Core.CardDesign]::Instructions -and $rules.Contains('无敌斩') -and
        $rules.Contains('属性增减|属性') -and $rules.Contains('专属交互|交互类型')) '请求缺少内置规范、示例或下拉目录'
    Check (!$inputText.Contains($icon) -and $inputText.Contains('暴击判定') -and $inputText.Contains('42%')) '发送了图标或缺少当前卡片和输入'
    $answerPlan = $plan.WithoutIcons().ToJson() | ConvertFrom-Json
    $answerPlan.cards[-1].value1 = 42
    Reply $ctx (Completion (Json @{ message = '已调整暴击率。'; plan = $answerPlan }))
    $answer = $task.WaitAsync($limit).GetAwaiter().GetResult()
    Check ($answer.Plan.Icon -ceq $icon -and $answer.Plan.ToCreation().Stack.CritChance -eq 42) '效果卡回填丢失原图标或数值'

    foreach ($body in 'not json', '{}', (Completion $fx 'length'), (Completion ($fx.Replace('burst','script')))) {
        $task = $ai::GenerateFx($cfg, '', '异常输出', $token)
        $ctx, $data = Request 'chat/completions'
        Reply $ctx $body
        Reject { $task.WaitAsync($limit).GetAwaiter().GetResult() } '允许非法或截断的输出'
    }
    $task = $ai::GeneratePixelIcon($cfg, '', '错误颜色', $token)
    $ctx, $data = Request 'chat/completions'
    $pixels.rows[0] = 'FFFFFFFFFFFFFFFF'
    Reply $ctx (Completion (Json $pixels))
    Reject { $task.WaitAsync($limit).GetAwaiter().GetResult() } '允许越界颜色'
    foreach ($image in @{ url = "$root/image" }, @{ b64_json = 'YWJj' }) {
        $task = $ai::GenerateImage($cfg, '', '模拟图片', $token)
        $ctx, $data = Request 'images/generations'
        Reply $ctx (Json @{ data = @($image) })
        Reject { $task.WaitAsync($limit).GetAwaiter().GetResult() } '允许图片链接或非法格式'
    }
    foreach ($status in 307, 429) {
        $task = $ai::GenerateFx($cfg, '', '模拟错误', $token)
        $ctx, $data = Request 'chat/completions'
        Reply $ctx '{}' $status
        Reject { $task.WaitAsync($limit).GetAwaiter().GetResult() } "未拒绝 HTTP $status"
    }
    $cancel = [Threading.CancellationTokenSource]::new()
    try {
        $task = $ai::GenerateFx($cfg, '', '取消请求', $cancel.Token)
        $ctx, $data = Request 'chat/completions'
        $cancel.Cancel()
        Reject { $task.WaitAsync($limit).GetAwaiter().GetResult() } '请求未取消' ([OperationCanceledException])
        $ctx.Response.Abort()
    }
    finally { $cancel.Dispose() }
    Reject { $ai::GenerateFx($cfg, '', '读取C:\sample\example', $token).WaitAsync($limit).GetAwaiter().GetResult() } '未拒绝个人路径'
    Check (!$server.GetContextAsync().Wait(300)) '存在额外请求、重定向或自动重试'
}
finally { $server.Close() }
Write-Host '本机模拟素材服务检查通过。未访问外部服务、游戏配置或 Windows 凭据。'
