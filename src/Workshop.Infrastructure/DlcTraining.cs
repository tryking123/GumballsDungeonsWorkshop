using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>给 M143679 世界树角色直接计入满培养属性。端游无需喂食或补写养成记录。</summary>
internal static class DlcTraining
{
    internal static DlcHero Train(DlcHero h)
    {
        // 包内生命、魔法已经包含五阶证书。装备按端游同成长类型的第五阶累计值，只计一次。
        var (attack, magic) = Growth(h.Id) switch
        {
            1 => (18, 3), 2 => (15, 6), 4 => (11, 10), 8 => (6, 15), 16 => (3, 18),
            _ => throw new InvalidDataException($"未知的 DLC 成长类型，角色 {h.Id}。")
        };
        var bonus = FullBonus(h.Id);
        return h with
        {
            Hp = h.Hp + bonus.Hp, Mp = h.Mp + bonus.Mp,
            Attack = h.Attack + attack + bonus.Attack, Magic = h.Magic + magic + bonus.Magic
        };
    }

    // 五种成长类型与三种称号主系相互独立。转系不改变角色固有的装备成长。
    internal static int Growth(int id) => id switch
    {
        15 or 62 or 83 or 90 or 93 or 104 or 106 or 110 or 149 or 157 or 165 or 187 or 193 or 216 or
        218 or 219 or 225 or 234 or 243 or 257 or 263 or 270 or 276 or 308 or 309 or 315 or 316 or
        327 or 335 or 339 or 353 or 354 or 363 or 368 or 395 or 399 or 415 or 419 => 1,
        35 or 68 or 71 or 81 or 85 or 91 or 97 or 102 or 107 or 108 or 119 or 122 or 127 or 131 or
        134 or 146 or 147 or 151 or 152 or 179 or 191 or 192 or 195 or 200 or 204 or 206 or 208 or
        209 or 211 or 213 or 215 or 229 or 231 or 264 or 265 or 268 or 275 or 277 or 282 or 284 or
        291 or 295 or 298 or 301 or 302 or 303 or 306 or 318 or 326 or 334 or 351 or 359 or 367 or
        377 or 393 or 398 or 406 or 410 or 413 => 2,
        16 or 22 or 28 or 29 or 82 or 101 or 109 or 123 or 124 or 126 or 128 or 137 or 138 or 143 or
        155 or 167 or 180 or 190 or 205 or 207 or 210 or 214 or 220 or 221 or 228 or 230 or 232 or
        248 or 249 or 252 or 256 or 258 or 261 or 266 or 267 or 273 or 278 or 283 or 290 or 299 or
        307 or 321 or 325 or 328 or 333 or 341 or 345 or 360 or 374 or 376 or 392 or 397 or 400 or
        402 or 405 or 407 or 411 or 414 or 418 or 420 => 8,
        49 or 63 or 80 or 86 or 169 or 203 or 233 or 245 or 260 or 271 or 274 or 281 or 286 or 289 or
        292 or 313 or 317 or 322 or 329 or 330 or 340 or 343 or 348 or 355 or 369 or 373 or 375 or
        403 or 404 or 412 or 417 or 421 or 422 => 16,
        _ => 4
    };

    // 按 20 格满喂食的累计增量分组，不依赖端游的喂食表。伏羲（313）的攻魔合计为 18。
    private static (int Hp, int Mp, int Attack, int Magic) FullBonus(int id) => id switch
    {
        321 or 355 => (75, 125, 2, 17),
        123 or 190 or 325 => (75, 125, 5, 14),
        64 or 109 or 154 or 226 or 230 or 330 or 343 => (75, 125, 7, 12),
        212 or 286 => (75, 125, 9, 10),
        49 or 169 or 297 => (85, 115, 4, 15),
        256 or 310 or 322 => (95, 105, 3, 16),
        289 or 329 => (95, 105, 4, 15),
        119 => (95, 105, 5, 14),
        128 or 199 or 271 or 281 or 375 => (95, 105, 6, 13),
        101 or 137 or 220 or 221 or 284 or 290 or 303 or 408 => (95, 105, 7, 12),
        245 => (95, 105, 9, 10),
        42 or 249 or 277 or 308 or 398 => (95, 105, 10, 9),
        181 or 182 or 183 or 184 or 194 or 366 => (100, 100, 9, 10),
        307 or 397 => (105, 95, 4, 15),
        231 or 279 => (105, 95, 6, 13),
        86 or 167 or 203 or 227 or 233 or 259 or 274 => (105, 95, 7, 12),
        200 => (105, 95, 8, 11),
        124 or 276 => (105, 95, 10, 9),
        417 => (110, 90, 7, 12),
        63 or 267 or 317 => (115, 85, 5, 14),
        82 or 155 or 202 or 292 or 373 or 405 or 407 or 411 or 414 or 418 or 421 or 422 => (115, 85, 7, 12),
        80 or 126 or 166 or 210 or 280 or 285 or 324 or 409 or 416 => (115, 85, 8, 11),
        28 or 143 or 146 or 208 or 326 or 376 => (115, 85, 9, 10),
        168 or 266 or 358 or 380 => (115, 85, 10, 9),
        84 or 172 or 209 => (115, 85, 11, 8),
        102 or 193 => (115, 85, 12, 7),
        344 or 388 => (120, 80, 10, 9),
        318 or 351 or 367 => (120, 80, 11, 8),
        91 or 192 or 314 => (120, 80, 12, 7),
        214 or 217 or 228 or 340 or 412 => (125, 75, 6, 13),
        205 or 293 => (125, 75, 7, 12),
        313 => (125, 75, 9, 9),
        29 or 138 or 140 or 189 or 268 or 278 or 302 or 339 or 360 or 420 => (125, 75, 9, 10),
        105 or 171 or 229 => (125, 75, 10, 9),
        71 or 151 or 334 => (125, 75, 11, 8),
        107 or 122 or 213 or 265 or 301 or 359 or 370 or 381 => (125, 75, 12, 7),
        97 or 147 or 234 or 242 or 413 => (125, 75, 13, 6),
        93 or 216 or 333 => (125, 75, 15, 4),
        224 or 345 => (130, 70, 7, 12),
        180 or 273 or 342 => (130, 70, 8, 11),
        258 or 299 => (135, 65, 5, 14),
        255 or 328 or 348 or 369 or 392 => (135, 65, 6, 13),
        22 => (135, 65, 7, 12),
        248 => (135, 65, 8, 11),
        207 or 232 or 252 or 400 or 402 or 403 or 404 => (135, 65, 9, 10),
        43 or 139 or 338 => (135, 65, 11, 8),
        108 or 127 or 187 or 260 or 399 or 410 => (135, 65, 13, 6),
        85 or 90 or 157 or 263 => (135, 65, 14, 5),
        16 or 283 or 374 => (140, 60, 7, 12),
        131 => (140, 60, 11, 8),
        243 or 419 => (140, 60, 13, 6),
        106 or 275 => (140, 60, 14, 5),
        9 or 65 or 191 or 195 or 282 or 306 or 331 or 341 or 363 or 391 => (145, 55, 10, 9),
        58 or 144 or 179 or 264 or 300 => (145, 55, 11, 8),
        34 or 201 or 294 or 315 or 362 or 394 => (145, 55, 12, 7),
        68 or 133 or 185 or 198 or 206 or 379 or 396 or 406 => (145, 55, 13, 6),
        110 or 270 or 327 => (145, 55, 14, 5),
        83 or 239 or 354 or 395 => (145, 55, 15, 4),
        261 or 262 => (155, 45, 12, 7),
        134 => (155, 45, 13, 6),
        15 or 215 or 218 => (155, 45, 14, 5),
        165 or 365 or 378 => (155, 45, 15, 4),
        62 or 257 or 335 => (155, 45, 17, 2),
        152 => (160, 40, 14, 5),
        81 or 186 or 204 or 254 or 272 or 377 or 401 => (165, 35, 12, 7),
        353 or 368 => (165, 35, 13, 6),
        104 or 295 or 316 or 323 or 393 or 415 => (165, 35, 15, 4),
        149 or 309 => (165, 35, 17, 2),
        219 or 298 => (175, 25, 13, 6),
        35 or 211 or 225 or 291 => (175, 25, 15, 4),
        _ => throw new InvalidDataException($"未知的 DLC 培养属性，角色 {id}。")
    };
}
