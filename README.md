# GrayRace 1.7 - 泰坦光矛溅射测试分支

临时测试分支。

当前的效果：

![图片](https://private-user-images.githubusercontent.com/56199415/726773708-8043703a-b264-4b94-88fb-fcb2c4e04884.png?jwt=eyJ0eXAiOiJKV1QiLCJhbGciOiJIUzI1NiJ9.eyJpc3MiOiJnaXRodWIuY29tIiwiYXVkIjoicmF3LmdpdGh1YnVzZXJjb250ZW50LmNvbSIsImtleSI6ImtleTUiLCJleHAiOjE3OTY2NTUwMjEsIm5iZiI6MTc5NjY1NDcyMSwicGF0aCI6Ii81NjE5OTQxNS83MjY3NzM3MDgtODA0MzcwM2EtYjI2NC00Yjk0LTg4ZmItZmNiMmM0ZTA0ODg0LnBuZz9YLUFtei1BbGdvcml0aG09QVdTNC1ITUFDLVNIQTI1NiZYLUFtei1DcmVkZW50aWFsPUFLSUFWQ09EWUxTQTUzUFFLNFpBJTJGMjAyNjEyMDclMkZ1cy1lYXN0LTElMkZzMyUyRmF3czRfcmVxdWVzdCZYLUFtei1EYXRlPTIwMjYxMjA3VDE0NDUyMVomWC1BbXotRXhwaXJlcz0zMDAmWC1BbXotU2lnbmF0dXJlPTU4MTJmMmU2MjY0YWEwYzZkMmY4OTJlMjI5Yjk5NDNlZjNlZjlhMGY3MmExZTdkOWZmYTZiOTRmYjdjZGNkYjImWC1BbXotU2lnbmVkSGVhZGVycz1ob3N0JnJlc3BvbnNlLWNvbnRlbnQtdHlwZT1pbWFnZSUyRnBuZyJ9.nGkZSPRrn2R2sa_tWzbCv1qGTfOlH_vIn4_bgSLp3JM)

当前的实现效果：对打击目标的**周围 1 格**范围(可用  `<splashRadius>` 调整) 内施加 50%( `<splashDamageFactor>`可调) 的主体伤害溅射

所以这种配置下会出现这种情况：

- 对于 Pawn，只有扎堆相邻的 Pawn 或物体才会受到溅射打击，对于聚集但是没有处于相邻状态的物体没有溅射伤害。
- 对于建筑 Thing，计算 Thing 的占地面积，然后根据占地面积的**周围 1 格**内进行 50% 溅射打击



## 构建流程

在 `./Source/GrayRace` 下新建 `Local.props`(或 `Directory.Build.props`) 文件，将下列内容将其中路径替换为自己的游戏实际路径：

```xml
<Project>
  <PropertyGroup>
    <RimWorldPath>X:/Steam/steamapps/common/RimWorld</RimWorldPath>
  </PropertyGroup>
</Project>

```
