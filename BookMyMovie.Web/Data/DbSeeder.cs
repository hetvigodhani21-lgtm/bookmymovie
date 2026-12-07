using BookMyMovie.Web.Models;
using BookMyMovie.Web.Options;
using BookMyMovie.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookMyMovie.Web.Data;

/// <summary>
/// Idempotent demo data: roles, demo accounts, a catalogue of recent Hindi films and a rolling week of shows.
/// Runs at every startup; each part only inserts what is missing.
/// </summary>
public sealed class DbSeeder(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IAppClock clock,
    IOptions<SeedOptions> seedOptions,
    ILogger<DbSeeder> logger)
{
    public const string DemoUser1Email = "demo1@bookmymovie.local";
    public const string DemoUser2Email = "demo2@bookmymovie.local";

    private static readonly TimeSpan[] ShowSlots =
    [
        new(10, 0, 0),
        new(13, 30, 0),
        new(17, 0, 0),
        new(20, 30, 0),
    ];

    /// <summary>
    /// Artwork bundled in wwwroot/images/movies for the demo films: each film's official poster (from its District
    /// listing, centre-cropped to 2:3) and a still from its official YouTube trailer as the backdrop. The artwork is
    /// copyrighted by the films' producers, so it is only suitable for a private demo.
    /// </summary>
    private static readonly Dictionary<string, (string Slug, string Credit)> DemoArtwork = new()
    {
        ["Drishyam: The Conclusion"] = ("drishyam-the-conclusion", "Official poster via District · trailer still from Panorama Studios on YouTube"),
        ["Prem Keetanu"] = ("prem-keetanu", "Official poster via District · trailer still from Avanika Films on YouTube"),
        ["The Vvaan: Force of the Forrest"] = ("the-vvaan", "Official poster via District · trailer still from Balaji Motion Pictures on YouTube"),
        ["Love Lottery"] = ("love-lottery", "Official poster via District · trailer still from Cinema-Ganj Films on YouTube"),
        ["Daayra"] = ("daayra", "Official poster via District · trailer still from Pen Movies on YouTube"),
        ["Vibe"] = ("vibe", "Official poster via District · trailer still from Amazon MGM Studios India on YouTube"),
        ["Haiwaan"] = ("haiwaan", "Official poster via District · trailer still from Zee Music Company on YouTube"),
        ["Prahaar: The Untold Story of Ujjwal Nikam"] = ("prahaar", "Official poster via District · trailer still from Maddock Films on YouTube"),
        ["Udta Teer"] = ("udta-teer", "Official poster via District · trailer still from Dharma Productions on YouTube"),
        ["Ramayana: Part 1"] = ("ramayana-part-1", "Official poster via District · trailer still from World Of Ramayana on YouTube"),
    };

    private const string BundledArtworkPath = "/images/movies/";

    /// <summary>The fictional films seeded before October 2026; see <see cref="ReplaceRetiredDemoMoviesAsync"/>.</summary>
    private static readonly string[] RetiredDemoTitles =
    [
        "Monsoon Letters", "Operation Blackwater", "The Quantum Garden", "Laugh Riot Express", "Kaveri Nights",
        "Pixel & Paws", "Godavari Gold", "Silent Peaks", "Pune Diaries",
    ];

    /// <summary>Demo cities, each with two fictional theatres. Ahmedabad was added in October 2026.</summary>
    private static readonly (string Name, string State, (string Name, string Address)[] Theatres)[] DemoCities =
    [
        ("Mumbai", "Maharashtra", [("Cineverse Andheri", "Link Road, Andheri West, Mumbai"), ("Galaxy Multiplex Lower Parel", "Senapati Bapat Marg, Lower Parel, Mumbai")]),
        ("Delhi NCR", "Delhi", [("Cineverse Saket", "Press Enclave Marg, Saket, New Delhi"), ("Starlight Cinemas Noida", "Sector 18, Noida")]),
        ("Bengaluru", "Karnataka", [("Galaxy Multiplex Koramangala", "80 Feet Road, Koramangala, Bengaluru"), ("Starlight Cinemas Whitefield", "ITPL Main Road, Whitefield, Bengaluru")]),
        ("Hyderabad", "Telangana", [("Cineverse Hitech City", "Madhapur, Hitech City, Hyderabad"), ("Regal Talkies Ameerpet", "Ameerpet X Roads, Hyderabad")]),
        ("Chennai", "Tamil Nadu", [("Galaxy Multiplex Velachery", "Velachery Main Road, Chennai"), ("Regal Talkies T. Nagar", "Usman Road, T. Nagar, Chennai")]),
        ("Pune", "Maharashtra", [("Starlight Cinemas Kothrud", "Paud Road, Kothrud, Pune"), ("Cineverse Viman Nagar", "Nagar Road, Viman Nagar, Pune")]),
        ("Ahmedabad", "Gujarat", [("Galaxy Multiplex SG Highway", "Sarkhej-Gandhinagar Highway, Thaltej, Ahmedabad"), ("Regal Talkies Prahlad Nagar", "Corporate Road, Prahlad Nagar, Ahmedabad")]),
    ];

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var options = seedOptions.Value;
        if (!options.Enabled)
        {
            return;
        }

        foreach (var role in new[] { Roles.Admin, Roles.Customer })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        await EnsureUserAsync(options.AdminEmail, "BookMyMovie Admin", options.AdminPassword, Roles.Admin);
        var demo1 = await EnsureUserAsync(DemoUser1Email, "Aarav Sharma", options.DemoPassword, Roles.Customer);
        var demo2 = await EnsureUserAsync(DemoUser2Email, "Diya Iyer", options.DemoPassword, Roles.Customer);

        if (!await db.Cities.AnyAsync(cancellationToken))
        {
            await SeedCatalogAsync(demo1, demo2, cancellationToken);
        }
        else
        {
            await ReplaceRetiredDemoMoviesAsync(demo1, demo2, cancellationToken);
            await AddMissingDemoCitiesAsync(cancellationToken);
        }

        await EnsureDemoArtworkAsync(cancellationToken);

        if (options.TopUpShows)
        {
            var added = await TopUpShowsAsync(days: 7, cancellationToken);
            if (added > 0)
            {
                logger.LogInformation("Scheduled {Count} demo shows for the coming week", added);
            }
        }
    }

    private async Task<ApplicationUser> EnsureUserAsync(string email, string fullName, string password, string role)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = fullName,
                CreatedAt = clock.Now,
            };

            var result = await userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not create seed user {email}: {string.Join("; ", result.Errors.Select(e => e.Description))}");
            }
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            await userManager.AddToRoleAsync(user, role);
        }

        return user;
    }

    private async Task SeedCatalogAsync(ApplicationUser demo1, ApplicationUser demo2, CancellationToken cancellationToken)
    {
        var now = clock.Now;
        var today = clock.Today;

        foreach (var city in DemoCities)
        {
            db.Cities.Add(CreateDemoCity(city));
        }

        var movies = CreateDemoMovies(now);
        db.Movies.AddRange(movies);
        AddDemoReviews(movies, demo1, demo2, now);

        db.Coupons.AddRange(
            new Coupon
            {
                Code = "FIRST50",
                Description = "Flat ₹50 off on orders of ₹200 or more",
                DiscountType = DiscountType.Flat,
                DiscountValue = 50,
                MinOrderAmount = 200,
                ValidFrom = today,
                ValidTo = today.AddYears(1).AddTicks(-1),
                PerUserLimit = 1,
            },
            new Coupon
            {
                Code = "MOVIE10",
                Description = "10% off, up to ₹100",
                DiscountType = DiscountType.Percentage,
                DiscountValue = 10,
                MaxDiscountAmount = 100,
                MinOrderAmount = 0,
                ValidFrom = today,
                ValidTo = today.AddYears(1).AddTicks(-1),
                PerUserLimit = 5,
            },
            new Coupon
            {
                Code = "MONSOON20",
                Description = "20% off monsoon special (expired)",
                DiscountType = DiscountType.Percentage,
                DiscountValue = 20,
                MaxDiscountAmount = 150,
                ValidFrom = today.AddMonths(-4),
                ValidTo = today.AddMonths(-1),
                PerUserLimit = 1,
            });

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded demo catalogue: {Cities} cities, {Movies} movies", DemoCities.Length, movies.Count);
    }

    /// <summary>Adds demo cities introduced after the database was first seeded; the show top-up then schedules them.</summary>
    private async Task AddMissingDemoCitiesAsync(CancellationToken cancellationToken)
    {
        var existing = await db.Cities.Select(c => c.Name).ToListAsync(cancellationToken);
        var missing = DemoCities.Where(c => !existing.Contains(c.Name, StringComparer.OrdinalIgnoreCase)).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        foreach (var city in missing)
        {
            db.Cities.Add(CreateDemoCity(city));
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Added demo cities: {Cities}", string.Join(", ", missing.Select(c => c.Name)));
    }

    /// <summary>A city whose theatres each have two 10 x 14 screens (2 recliner rows, 4 premium rows).</summary>
    private static City CreateDemoCity((string Name, string State, (string Name, string Address)[] Theatres) demo)
    {
        var city = new City { Name = demo.Name, State = demo.State };
        foreach (var (theatreName, address) in demo.Theatres)
        {
            var theatre = new Theatre { Name = theatreName, Address = address };
            foreach (var screenName in new[] { "Audi 1", "Audi 2" })
            {
                var screen = new Screen
                {
                    Name = screenName,
                    Rows = 10,
                    SeatsPerRow = 14,
                    ReclinerRows = 2,
                    PremiumRows = 4,
                    AisleAfter = 7,
                };
                foreach (var seat in SeatLayout.Generate(screen.Rows, screen.SeatsPerRow, screen.ReclinerRows, screen.PremiumRows))
                {
                    screen.Seats.Add(seat);
                }

                theatre.Screens.Add(screen);
            }

            city.Theatres.Add(theatre);
        }

        return city;
    }

    /// <summary>
    /// Databases seeded before October 2026 have a catalogue of fictional films. Hides those films, deletes their
    /// upcoming shows that nobody has booked (booked shows and booking history stay) and adds the current demo
    /// films, which the show top-up then schedules into the freed slots.
    /// </summary>
    private async Task ReplaceRetiredDemoMoviesAsync(ApplicationUser demo1, ApplicationUser demo2, CancellationToken cancellationToken)
    {
        var retiredTitles = RetiredDemoTitles.ToList();
        var retired = await db.Movies
            .Where(m => m.IsActive && retiredTitles.Contains(m.Title))
            .ToListAsync(cancellationToken);
        if (retired.Count == 0)
        {
            return;
        }

        var now = clock.Now;
        foreach (var movie in retired)
        {
            movie.IsActive = false;

            // Their bundled photos no longer ship with the app; admin uploads are kept.
            if (movie.PosterPath?.StartsWith(BundledArtworkPath, StringComparison.Ordinal) == true)
            {
                movie.PosterPath = null;
                movie.ImageCredit = null;
            }

            if (movie.BackdropPath?.StartsWith(BundledArtworkPath, StringComparison.Ordinal) == true)
            {
                movie.BackdropPath = null;
            }
        }

        var existingTitles = await db.Movies.Select(m => m.Title).ToListAsync(cancellationToken);
        var added = CreateDemoMovies(now)
            .Where(m => !existingTitles.Contains(m.Title, StringComparer.OrdinalIgnoreCase))
            .ToList();
        db.Movies.AddRange(added);
        AddDemoReviews(added, demo1, demo2, now);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var retiredIds = retired.Select(m => m.Id).ToList();
        var removedShows = await db.Shows
            .Where(s => retiredIds.Contains(s.MovieId) && s.StartTime > now && !s.Bookings.Any())
            .ExecuteDeleteAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation(
            "Replaced {Retired} fictional demo movies with {Added} recent Hindi films and deleted {Shows} of their unbooked upcoming shows",
            retired.Count, added.Count, removedShows);
    }

    /// <summary>
    /// Hindi films in cinemas or about to open as of October 2026, with their official trailers. Certificates and
    /// runtimes are the CBFC figures for films already certified. The three upcoming films weren't certified yet:
    /// their runtimes come from early listings (Ramayana's is a placeholder) and their certificates are
    /// placeholders, to be corrected in Admin > Movies once announced.
    /// </summary>
    private static List<Movie> CreateDemoMovies(DateTime createdAt)
    {
        var movies = new List<Movie>
        {
            new() { Title = "Drishyam: The Conclusion", Language = "Hindi", Genres = "Crime, Drama, Thriller", Certificate = "UA16+", DurationMinutes = 150,
                ReleaseDate = new DateTime(2026, 10, 2), TrailerYouTubeId = "MFQFxsDWbA8",
                Description = "Vijay Salgaonkar has guarded his family's secret for years. In the final chapter of the Drishyam trilogy, Meera Deshmukh is still searching for the truth about her son, and a formidable new rival joins the hunt. Ajay Devgn, Tabu, Shriya Saran and Jaideep Ahlawat star; Abhishek Pathak directs." },
            new() { Title = "Prem Keetanu", Language = "Hindi", Genres = "Comedy, Romance", Certificate = "UA16+", DurationMinutes = 138,
                ReleaseDate = new DateTime(2026, 10, 2), TrailerYouTubeId = "dIvl0OgFRRo",
                Description = "Fresh out of college with no job, no plan and a recent heartbreak, Vishal falls for Suhani, and his insecurities keep getting in the way. A Hindi adaptation of the Malayalam hit Premalu, starring Veer Pahariya, Aafiya Sayed and Aparshakti Khurana; directed by Apoorv Singh Karki." },
            new() { Title = "The Vvaan: Force of the Forrest", Language = "Hindi", Genres = "Fantasy, Thriller", Certificate = "UA16+", DurationMinutes = 136,
                ReleaseDate = new DateTime(2026, 9, 25), TrailerYouTubeId = "ed6E9UFv7jQ",
                Description = "Rishi, a rationalist, returns to his ancestral village with his wife Mamta over a land deal and is drawn into the mystery of a forbidden forest and the legend of Van Devi. A folklore thriller with Sidharth Malhotra, Tamannaah Bhatia and Sunil Grover, directed by Deepak Kumar Mishra of Panchayat." },
            new() { Title = "Love Lottery", Language = "Hindi", Genres = "Mystery, Thriller", Certificate = "A", DurationMinutes = 141,
                ReleaseDate = new DateTime(2026, 9, 25), TrailerYouTubeId = "dW8Hrfv_Cuk",
                Description = "Kartik Saxena thought marrying Bharani was his lucky break. Then the marriage ends in a murder case, and all eyes turn to Kartik: guilty, or just unlucky in love? Akshay Oberoi and Heli Daruwala star in Arvind Pandey's courtroom thriller." },
            new() { Title = "Daayra", Language = "Hindi", Genres = "Crime, Drama", Certificate = "A", DurationMinutes = 143,
                ReleaseDate = new DateTime(2026, 9, 18), TrailerYouTubeId = "khru4exyahg",
                Description = "Four men accused of a brutal crime are killed in an alleged police encounter, and Ajooni Kohli is sent to find out what really happened. In a second timeline, Raman Kumar investigates the original case. Kareena Kapoor Khan and Prithviraj Sukumaran star in Meghna Gulzar's drama about where law ends and justice begins." },
            new() { Title = "Vibe", Language = "Hindi", Genres = "Action, Comedy", Certificate = "A", DurationMinutes = 145,
                ReleaseDate = new DateTime(2026, 9, 18), TrailerYouTubeId = "meknZizkusk",
                Description = "A software developer and his friend, just out of rehab and newly hired at the same company, are abducted by a national security agent and pushed into a secret mission they are nowhere near ready for. Kunal Kemmu directs and stars, with Preity Zinta and Sparsh Shrivastava." },
            new() { Title = "Haiwaan", Language = "Hindi", Genres = "Action, Thriller", Certificate = "UA16+", DurationMinutes = 164,
                ReleaseDate = new DateTime(2026, 9, 11), TrailerYouTubeId = "Bm5S7ZKk6K8",
                Description = "Priyadarshan remakes his Malayalam hit Oppam: a blind man who works in an upscale Mumbai housing society takes on a killer bent on revenge. Saif Ali Khan plays the hero and Akshay Kumar the villain, with Saiyami Kher, Shriya Pilgaonkar and Boman Irani." },
            new() { Title = "Prahaar: The Untold Story of Ujjwal Nikam", Language = "Hindi", Genres = "Biography, Drama", Certificate = "UA16+", DurationMinutes = 140,
                ReleaseDate = new DateTime(2026, 10, 16), TrailerYouTubeId = "qGbvEhKhaWA",
                Description = "The story of public prosecutor Ujjwal Nikam, from the 1993 Bombay bombings case to the trial of Ajmal Kasab after the 26/11 attacks. Rajkummar Rao plays Nikam, with Wamiqa Gabbi, Jaideep Ahlawat and Sikandar Kher; directed by Avinash Arun." },
            new() { Title = "Udta Teer", Language = "Hindi", Genres = "Action, Comedy", Certificate = "UA13+", DurationMinutes = 144,
                ReleaseDate = new DateTime(2026, 10, 23), TrailerYouTubeId = "hN_ZUElLH44",
                Description = "A Pakistani spy loses his memory in a blast and wakes up convinced he is an Indian counter-terrorism officer. Ayushmann Khurrana and Sara Ali Khan lead this spy comedy written and directed by Aakash Kaushik, with Rahul Bose and Ram Kapoor." },
            new() { Title = "Ramayana: Part 1", Language = "Hindi", Genres = "Action, Drama, Mythology", Certificate = "U", DurationMinutes = 180,
                ReleaseDate = new DateTime(2026, 11, 6), TrailerYouTubeId = "lNaSdnz2I8g",
                Description = "Nitesh Tiwari's retelling of the epic follows Prince Rama from Ayodhya to his exile in the Dandaka forest and the abduction of Sita by Ravana. Ranbir Kapoor plays Rama, Sai Pallavi Sita and Yash Ravana, with Sunny Deol as Hanuman." },
        };

        foreach (var movie in movies)
        {
            movie.CreatedAt = createdAt;
        }

        return movies;
    }

    /// <summary>Sample ratings from the two demo customers.</summary>
    private static void AddDemoReviews(IEnumerable<Movie> movies, ApplicationUser demo1, ApplicationUser demo2, DateTime now)
    {
        var reviews = new (string Title, ApplicationUser User, int Rating, string Comment)[]
        {
            ("Drishyam: The Conclusion", demo1, 5, "A fitting finale. Ajay Devgn and Tabu are terrific, and the last half hour kept the whole hall guessing."),
            ("Drishyam: The Conclusion", demo2, 4, "A little long, but Jaideep Ahlawat is a great addition and the climax delivers."),
            ("Prem Keetanu", demo1, 4, "Light, breezy and funny. A good one to watch with friends."),
            ("The Vvaan: Force of the Forrest", demo2, 4, "The forest and the folklore look gorgeous. The second half gets crowded, but see it on a big screen."),
            ("Daayra", demo1, 4, "Uncomfortable in the best way. Prithviraj is outstanding."),
            ("Haiwaan", demo2, 3, "Saif is excellent and Akshay makes a menacing villain, but the first hour drags."),
        };

        var byTitle = movies.ToDictionary(m => m.Title);
        foreach (var (title, user, rating, comment) in reviews)
        {
            if (byTitle.TryGetValue(title, out var movie))
            {
                movie.Reviews.Add(new Review { UserId = user.Id, Rating = rating, Comment = comment, CreatedAt = now, UpdatedAt = now });
            }
        }
    }

    /// <summary>Attaches the bundled artwork to demo movies that don't have their own images yet (admin uploads are never replaced).</summary>
    private async Task EnsureDemoArtworkAsync(CancellationToken cancellationToken)
    {
        // The bundled files were Pexels stand-ins before the official posters replaced them under the same names,
        // so credits that still name Pexels photographers are refreshed as well.
        var titles = DemoArtwork.Keys.ToList();
        var movies = await db.Movies
            .Where(m => titles.Contains(m.Title)
                        && (m.PosterPath == null || m.BackdropPath == null
                            || (m.PosterPath.StartsWith(BundledArtworkPath) && m.ImageCredit != null && m.ImageCredit.EndsWith(" on Pexels"))))
            .ToListAsync(cancellationToken);

        foreach (var movie in movies)
        {
            var (slug, credit) = DemoArtwork[movie.Title];
            movie.PosterPath ??= $"{BundledArtworkPath}{slug}-poster.jpg";
            movie.BackdropPath ??= $"{BundledArtworkPath}{slug}-backdrop.jpg";
            if (movie.PosterPath.StartsWith(BundledArtworkPath, StringComparison.Ordinal)
                && (movie.ImageCredit is null || movie.ImageCredit.EndsWith(" on Pexels", StringComparison.Ordinal)))
            {
                movie.ImageCredit = credit;
            }
        }

        if (movies.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Attached demo artwork to {Count} movies", movies.Count);
        }
    }

    /// <summary>Gives every active screen four shows a day for the next <paramref name="days"/> days, skipping days it already has shows.</summary>
    private async Task<int> TopUpShowsAsync(int days, CancellationToken cancellationToken)
    {
        var now = clock.Now;
        var today = clock.Today;
        var endDate = today.AddDays(days);

        var movies = await db.Movies.AsNoTracking()
            .Where(m => m.IsActive)
            .OrderBy(m => m.Id)
            .ToListAsync(cancellationToken);

        var screenIds = await db.Screens.AsNoTracking()
            .Where(s => s.Theatre.IsActive && s.Theatre.City.IsActive && s.Seats.Any())
            .OrderBy(s => s.Id)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

        var scheduledDays = await db.Shows.AsNoTracking()
            .Where(s => s.StartTime >= today && s.StartTime < endDate)
            .Select(s => new { s.ScreenId, s.StartTime })
            .ToListAsync(cancellationToken);

        var covered = scheduledDays.Select(s => (s.ScreenId, s.StartTime.Date)).ToHashSet();
        var added = 0;

        for (var dayOffset = 0; dayOffset < days; dayOffset++)
        {
            var day = today.AddDays(dayOffset);
            var playing = movies.Where(m => m.ReleaseDate <= day).ToList();
            if (playing.Count == 0)
            {
                continue;
            }

            var weekendSurcharge = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 30m : 0m;

            foreach (var screenId in screenIds)
            {
                if (covered.Contains((screenId, day)))
                {
                    continue;
                }

                for (var slot = 0; slot < ShowSlots.Length; slot++)
                {
                    var start = day + ShowSlots[slot];
                    if (start <= now.AddMinutes(30))
                    {
                        continue;
                    }

                    var movie = playing[(screenId * 3 + slot + dayOffset) % playing.Count];
                    var eveningSurcharge = slot >= 2 ? 20m : 0m;

                    db.Shows.Add(new Show
                    {
                        MovieId = movie.Id,
                        ScreenId = screenId,
                        StartTime = start,
                        EndTime = start.AddMinutes(movie.DurationMinutes + ShowScheduling.CleaningBufferMinutes),
                        RegularPrice = 180m + weekendSurcharge + eveningSurcharge,
                        PremiumPrice = 260m + weekendSurcharge + eveningSurcharge,
                        ReclinerPrice = 450m + weekendSurcharge + eveningSurcharge,
                    });
                    added++;
                }
            }
        }

        if (added > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return added;
    }
}
